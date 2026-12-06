using Npgsql;
using NpgsqlTypes;
using SqlThunderstorm.Domain.Entities;
using SqlThunderstorm.Domain.Services;
using System.Diagnostics;

namespace SqlThunderstorm.Infrastructure.PostgreSql.Service
{
    /// <summary>
    /// PostgreSQL implementation of <see cref="ISqlEngine"/> (Npgsql). The whole script is sent as one
    /// command: Npgsql splits it into statements and PostgreSQL runs them in one implicit transaction,
    /// like pgAdmin does (a failing statement rolls the previous ones back; VACUUM, CREATE DATABASE…
    /// must be run alone). Cancellation is native: Npgsql sends a cancel request to the server.
    /// </summary>
    public sealed class PostgreSqlEngine : ISqlEngine
    {
        /// <summary>Listing databases is interactive (Settings page): fail fast on an unreachable server.</summary>
        private const int ListConnectTimeoutSeconds = 10;

        public DatabaseEngine Engine => DatabaseEngine.PostgreSql;

        public async Task<DataResult> ExecuteAsync(string script, Database database, CancellationToken cancellationToken)
        {
            List<ResultTable> tables = [];
            int? recordsAffected;
            string? errorMessage = null;
            Stopwatch stopwatch = new Stopwatch();

            // A failing database (connection or SQL error) is reported in its own result instead of
            // aborting the whole run: the other databases and the following files keep executing.
            try
            {
                await using NpgsqlConnection connection = new NpgsqlConnection(BuildConnectionString(database));
                await connection.OpenAsync(cancellationToken);

                stopwatch.Start();

                await using NpgsqlCommand command = new NpgsqlCommand(script, connection);
                await using (NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken))
                {
                    await ReadTablesAsync(reader, tables, cancellationToken);
                    await reader.CloseAsync();

                    // Rows of INSERT/UPDATE/DELETE/MERGE (SELECT excluded); -1 when there were none
                    recordsAffected = reader.RecordsAffected < 0 ? null : reader.RecordsAffected;
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException && !cancellationToken.IsCancellationRequested)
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

        /// <summary>
        /// Databases of <c>pg_database</c> without the templates (and those refusing connections), read from the
        /// <c>postgres</c> maintenance database.
        /// </summary>
        public async Task<DatabaseListResult> ListDatabasesAsync(Server server, string? serviceName, CancellationToken cancellationToken)
        {
            Database connectTo = new Database { Server = server, DatabaseName = "postgres", Username = null, Password = null };
            NpgsqlConnectionStringBuilder builder = new NpgsqlConnectionStringBuilder(BuildConnectionString(connectTo))
            {
                Timeout = ListConnectTimeoutSeconds
            };
            DatabaseListResult result;

            try
            {
                await using NpgsqlConnection connection = new NpgsqlConnection(builder.ConnectionString);
                await connection.OpenAsync(cancellationToken);

                await using NpgsqlCommand command = new NpgsqlCommand(
                    "SELECT datname FROM pg_database WHERE NOT datistemplate AND datallowconn ORDER BY datname", connection);
                await using NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken);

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

        private static async Task ReadTablesAsync(NpgsqlDataReader reader, List<ResultTable> tables, CancellationToken cancellationToken)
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
                        // Duplicate column names (SELECT 1, 1): the last one wins, as with SQL Server
                        row[columns[i]] = reader.IsDBNull(i) ? null : PostgreSqlValueConverter.Convert(ReadValue(reader, i));
                    }
                    rows.Add(row);
                }

                // Keep empty result sets so the Nth SELECT always maps to Tables[N] on every database
                tables.Add(new ResultTable { Columns = columns, Rows = rows });
            }
            while (await reader.NextResultAsync(cancellationToken));
        }

        /// <summary>
        /// The default .NET value of the column, or a fallback for the values it cannot hold: an interval
        /// with months (not a TimeSpan), a numeric beyond decimal or NaN (exact text). Anything else unreadable is
        /// shown as text instead of failing the whole result.
        /// </summary>
        private static object ReadValue(NpgsqlDataReader reader, int ordinal)
        {
            object? value;

            try
            {
                value = reader.GetValue(ordinal);
            }
            catch (Exception ex) when (ex is InvalidCastException or OverflowException or NotSupportedException)
            {
                string typeName = reader.GetDataTypeName(ordinal);
                value = typeName switch
                {
                    "interval" => reader.GetFieldValue<NpgsqlInterval>(ordinal),
                    "numeric" => ReadNumericText(reader, ordinal),
                    _ => $"({typeName}: {ex.Message})"
                };
            }

            return value;
        }

        private static string ReadNumericText(NpgsqlDataReader reader, int ordinal)
        {
            using Stream stream = reader.GetStream(ordinal);
            using MemoryStream buffer = new MemoryStream();
            stream.CopyTo(buffer);

            string text = PostgreSqlValueConverter.DecodeNumeric(buffer.ToArray());

            return text;
        }

        private static string BuildConnectionString(Database database)
        {
            Server server = database.Server;
            NpgsqlConnectionStringBuilder builder = new NpgsqlConnectionStringBuilder
            {
                Host = server.HostName,
                Port = server.Port,
                Database = database.DatabaseName,
                Username = string.IsNullOrWhiteSpace(database.Username) ? server.DefaultUserName ?? "postgres" : database.Username,
                Password = string.IsNullOrWhiteSpace(database.Password) ? server.DefaultPassword : database.Password,
                ApplicationName = "SQL Thunderstorm"
            };

            return builder.ConnectionString;
        }
    }
}
