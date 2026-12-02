using System.Diagnostics;
using Microsoft.Data.SqlClient;
using SqlThunderstorm.Domain.Entities;
using SqlThunderstorm.Domain.Services;

namespace SqlThunderstorm.Infrastructure.SQLServer.Service
{
    /// <summary>SQL Server implementation of <see cref="ISqlEngine"/> (Microsoft.Data.SqlClient).</summary>
    public sealed class SqlServerEngine : ISqlEngine
    {
        /// <summary>Listing databases is interactive (Settings page): fail fast on an unreachable server.</summary>
        private const int ListConnectTimeoutSeconds = 10;

        public DatabaseEngine Engine => DatabaseEngine.SqlServer;

        public async Task<DataResult> ExecuteAsync(string script, Database database, CancellationToken cancellationToken)
        {
            Server server = database.Server;
            SqlConnectionStringBuilder builder = new SqlConnectionStringBuilder
            {
                DataSource = $"{server.HostName},{server.Port}",
                InitialCatalog = database.DatabaseName,
                UserID = string.IsNullOrWhiteSpace(database.Username) ? server.DefaultUserName : database.Username,
                Password = string.IsNullOrWhiteSpace(database.Password) ? server.DefaultPassword : database.Password,
                Encrypt = false,
                TrustServerCertificate = true,
                MultipleActiveResultSets = true
            };

            List<ResultTable> tables = [];
            int? recordsAffected;
            string? errorMessage = null;
            Stopwatch stopwatch = new Stopwatch();

            // A failing database (connection or SQL error) is reported in its own result instead of
            // aborting the whole run: the other databases and the following files keep executing.
            try
            {
                await using SqlConnection connection = new SqlConnection(builder.ConnectionString);
                await connection.OpenAsync(cancellationToken);

                stopwatch.Start();

                await using SqlCommand command = new SqlCommand(script, connection);
                await using SqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken);

                await ReadTablesAsync(reader, tables, cancellationToken);

                recordsAffected = reader.RecordsAffected < 0 ? null : reader.RecordsAffected;
            }
            catch (SqlException ex) when (!cancellationToken.IsCancellationRequested)
            {
                errorMessage = ex.Message;
                tables.Clear();
                recordsAffected = null;
            }

            stopwatch.Stop();

            DataResult dataResult = new DataResult
            {
                Database = database,
                Tables = tables,
                RecordsAffected = recordsAffected,
                Duration = stopwatch.Elapsed,
                ErrorMessage = errorMessage
            };

            return dataResult;
        }

        /// <summary>Databases of <c>sys.databases</c> without the system ones (master, tempdb, model, msdb: ids 1-4).</summary>
        public async Task<DatabaseListResult> ListDatabasesAsync(Server server, string? serviceName, CancellationToken cancellationToken)
        {
            SqlConnectionStringBuilder builder = new SqlConnectionStringBuilder
            {
                DataSource = $"{server.HostName},{server.Port}",
                InitialCatalog = "master",
                UserID = server.DefaultUserName ?? "",
                Password = server.DefaultPassword ?? "",
                Encrypt = false,
                TrustServerCertificate = true,
                ConnectTimeout = ListConnectTimeoutSeconds
            };

            DatabaseListResult result;

            try
            {
                await using SqlConnection connection = new SqlConnection(builder.ConnectionString);
                await connection.OpenAsync(cancellationToken);

                await using SqlCommand command = new SqlCommand("SELECT name FROM sys.databases WHERE database_id > 4 ORDER BY name", connection);
                await using SqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken);

                List<string> databases = [];
                while (await reader.ReadAsync(cancellationToken))
                {
                    databases.Add(reader.GetString(0));
                }

                result = DatabaseListResult.Success(databases);
            }
            catch (Exception ex) when (ex is not OperationCanceledException && !cancellationToken.IsCancellationRequested)
            {
                result = DatabaseListResult.Failure(ex.Message);
            }

            return result;
        }

        private static async Task ReadTablesAsync(SqlDataReader reader, List<ResultTable> tables, CancellationToken cancellationToken)
        {
            do
            {
                if (reader.FieldCount == 0)
                {
                    continue;
                }

                string[] columns = new string[reader.FieldCount];
                for (int i = 0; i < reader.FieldCount; i++)
                {
                    columns[i] = reader.GetName(i);
                }

                List<Dictionary<string, object?>> rows = [];
                while (await reader.ReadAsync(cancellationToken))
                {
                    Dictionary<string, object?> row = new Dictionary<string, object?>(columns.Length);
                    for (int i = 0; i < columns.Length; i++)
                    {
                        row[columns[i]] = reader.IsDBNull(i) ? null : reader.GetValue(i);
                    }
                    rows.Add(row);
                }

                // Keep empty result sets so the Nth SELECT always maps to Tables[N] on every database
                tables.Add(new ResultTable { Columns = columns, Rows = rows });
            }
            while (await reader.NextResultAsync(cancellationToken));
        }
    }
}
