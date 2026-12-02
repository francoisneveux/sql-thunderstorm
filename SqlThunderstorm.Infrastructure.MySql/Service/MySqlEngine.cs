using System.Diagnostics;
using MySqlConnector;
using SqlThunderstorm.Domain.Entities;
using SqlThunderstorm.Domain.Services;

namespace SqlThunderstorm.Infrastructure.MySql.Service
{
    /// <summary>
    /// MySQL / MariaDB implementation of <see cref="ISqlEngine"/> (MySqlConnector). The whole script is sent as
    /// one multi-statement command: the server runs the statements in order in autocommit mode, like MySQL
    /// Workbench, so a failing statement stops the script but the previous ones stay committed. Cancellation is
    /// native: MySqlConnector sends <c>KILL QUERY</c> on a separate connection.
    /// </summary>
    public sealed class MySqlEngine : ISqlEngine
    {
        /// <summary>Listing databases is interactive (Settings page): fail fast on an unreachable server.</summary>
        private const uint ListConnectTimeoutSeconds = 10;

        private static readonly HashSet<string> SystemSchemas = new(StringComparer.OrdinalIgnoreCase)
        {
            "information_schema", "mysql", "performance_schema", "sys"
        };

        public DatabaseEngine Engine => DatabaseEngine.MySql;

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
                await using MySqlConnection connection = new MySqlConnection(BuildConnectionString(database));
                await connection.OpenAsync(cancellationToken);

                stopwatch.Start();

                await using MySqlCommand command = new MySqlCommand(script, connection);
                await using (MySqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken))
                {
                    await ReadTablesAsync(reader, tables, cancellationToken);
                    await reader.CloseAsync();

                    // Rows of INSERT/UPDATE/DELETE (rows matched for UPDATE); -1 when there were none
                    recordsAffected = reader.RecordsAffected < 0 ? null : reader.RecordsAffected;
                }

                // A killed SLEEP() returns 1 instead of failing: the script must still end as cancelled
                cancellationToken.ThrowIfCancellationRequested();
            }
            catch (Exception ex) when (ex is not OperationCanceledException && cancellationToken.IsCancellationRequested)
            {
                // The query killed by the cancellation surfaces as "Query execution was interrupted"
                throw new OperationCanceledException(ex.Message, ex, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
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

        /// <summary><c>SHOW DATABASES</c> without the system schemas (<see cref="IsSystemSchema"/>).</summary>
        public async Task<DatabaseListResult> ListDatabasesAsync(Server server, string? serviceName, CancellationToken cancellationToken)
        {
            Database connectTo = new Database { Server = server, DatabaseName = "", Username = null, Password = null };
            MySqlConnectionStringBuilder builder = new MySqlConnectionStringBuilder(BuildConnectionString(connectTo))
            {
                ConnectionTimeout = ListConnectTimeoutSeconds
            };
            DatabaseListResult result;

            try
            {
                await using MySqlConnection connection = new MySqlConnection(builder.ConnectionString);
                await connection.OpenAsync(cancellationToken);

                await using MySqlCommand command = new MySqlCommand("SHOW DATABASES", connection);
                await using MySqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken);

                List<string> databases = [];
                while (await reader.ReadAsync(cancellationToken))
                {
                    string name = reader.GetString(0);
                    if (!IsSystemSchema(name))
                    {
                        databases.Add(name);
                    }
                }

                databases.Sort(StringComparer.OrdinalIgnoreCase);
                result = DatabaseListResult.Success(databases);
            }
            catch (Exception ex) when (ex is not OperationCanceledException && !cancellationToken.IsCancellationRequested)
            {
                result = DatabaseListResult.Failure(ex.Message);
            }

            return result;
        }

        /// <summary>Schemas of MySQL / MariaDB itself: <c>information_schema</c>, <c>mysql</c>, <c>performance_schema</c>, <c>sys</c>.</summary>
        public static bool IsSystemSchema(string name)
        {
            return SystemSchemas.Contains(name);
        }

        private static async Task ReadTablesAsync(MySqlDataReader reader, List<ResultTable> tables, CancellationToken cancellationToken)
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
                        row[columns[i]] = reader.IsDBNull(i) ? null : MySqlValueConverter.Convert(ReadValue(reader, i));
                    }
                    rows.Add(row);
                }

                // Keep empty result sets so the Nth SELECT always maps to Tables[N] on every database
                tables.Add(new ResultTable { Columns = columns, Rows = rows });
            }
            while (await reader.NextResultAsync(cancellationToken));
        }

        /// <summary>
        /// The default .NET value of the column, or a fallback for the values it cannot hold: a DECIMAL beyond
        /// <see cref="decimal"/> (up to 65 digits in MySQL, read as exact text). Anything else unreadable is shown
        /// as text instead of failing the whole result.
        /// </summary>
        private static object ReadValue(MySqlDataReader reader, int ordinal)
        {
            object? value;

            try
            {
                value = reader.GetValue(ordinal);
            }
            catch (Exception ex) when (ex is InvalidCastException or OverflowException or FormatException or NotSupportedException)
            {
                string typeName = reader.GetDataTypeName(ordinal);
                value = typeName == "DECIMAL" ? reader.GetFieldValue<MySqlDecimal>(ordinal).ToString() : $"({typeName}: {ex.Message})";
            }

            return value;
        }

        private static string BuildConnectionString(Database database)
        {
            Server server = database.Server;
            MySqlConnectionStringBuilder builder = new MySqlConnectionStringBuilder
            {
                Server = server.HostName,
                Port = (uint)server.Port,
                Database = database.DatabaseName,
                UserID = string.IsNullOrWhiteSpace(database.Username) ? server.DefaultUserName ?? "root" : database.Username,
                Password = string.IsNullOrWhiteSpace(database.Password) ? server.DefaultPassword : database.Password,
                ApplicationName = "SQL Thunderstorm",
                // SET @x = 1; SELECT @x: without it MySqlConnector takes @x for a missing command parameter
                AllowUserVariables = true,
                // DATETIME '0000-00-00' cannot be a DateTime: read every DATETIME as MySqlDateTime (converted to text if invalid)
                AllowZeroDateTime = true,
                // caching_sha2_password (MySQL 8 default) needs the server RSA key when the connection is not TLS
                AllowPublicKeyRetrieval = true
            };

            return builder.ConnectionString;
        }
    }
}
