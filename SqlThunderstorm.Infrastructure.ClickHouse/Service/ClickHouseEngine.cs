using ClickHouse.Driver.ADO;
using ClickHouse.Driver.ADO.Readers;
using SqlThunderstorm.Domain.Entities;
using SqlThunderstorm.Domain.Services;
using System.Diagnostics;

namespace SqlThunderstorm.Infrastructure.ClickHouse.Service
{
    /// <summary>
    /// ClickHouse implementation of <see cref="ISqlEngine"/> (official ClickHouse.Driver, HTTP interface).
    /// ClickHouse runs one statement per query, so the script is split on <c>;</c> and the statements
    /// run one after the other on the same connection; the first failing statement stops the script.
    /// </summary>
    public sealed class ClickHouseEngine : ISqlEngine
    {
        /// <summary>Ports served over HTTPS by ClickHouse (8443 is the standard one, ClickHouse Cloud included).</summary>
        private static readonly int[] HttpsPorts = [443, 8443];

        private static readonly TimeSpan KillTimeout = TimeSpan.FromSeconds(5);

        public DatabaseEngine Engine => DatabaseEngine.ClickHouse;

        public async Task<DataResult> ExecuteAsync(string script, Database database, CancellationToken cancellationToken)
        {
            string connectionString = BuildConnectionString(database);
            IReadOnlyList<string> statements = ClickHouseScriptSplitter.Split(script);

            List<ResultTable> tables = [];
            long writtenRows = 0;
            string? errorMessage = null;
            int statementNumber = 0;
            Stopwatch stopwatch = new Stopwatch();

            // A failing database (connection or SQL error) is reported in its own result instead of
            // aborting the whole run: the other databases and the following files keep executing.
            try
            {
                await using ClickHouseConnection connection = new ClickHouseConnection(connectionString);
                await connection.OpenAsync(cancellationToken);

                stopwatch.Start();

                foreach (string statement in statements)
                {
                    statementNumber++;
                    writtenRows += await ExecuteStatementAsync(connection, connectionString, statement, tables, cancellationToken);
                }
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                errorMessage = statements.Count > 1 ? $"Statement {statementNumber}: {ex.Message}" : ex.Message;
                tables.Clear();
                writtenRows = 0;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Cancelled while the HTTP response was being read (or the query was killed): the driver
                // may surface it as an I/O or server error; callers expect OperationCanceledException.
                throw new OperationCanceledException("The ClickHouse query was cancelled", ex, cancellationToken);
            }

            stopwatch.Stop();

            DataResult dataResult = new DataResult
            {
                Database = database,
                Tables = tables,
                // written_rows of the X-ClickHouse-Summary header: INSERTs only (mutations are asynchronous
                // and DDL writes nothing), so 0 is reported as "no count".
                RecordsAffected = writtenRows > 0 ? (int)Math.Min(writtenRows, int.MaxValue) : null,
                Duration = stopwatch.Elapsed,
                ErrorMessage = errorMessage
            };

            return dataResult;
        }

        /// <summary>Databases of <c>system.databases</c> without the system ones (<c>system</c>, <c>INFORMATION_SCHEMA</c>).</summary>
        public async Task<DatabaseListResult> ListDatabasesAsync(Server server, string? serviceName, CancellationToken cancellationToken)
        {
            Database connectTo = new Database { Server = server, DatabaseName = "default", Username = null, Password = null };
            DatabaseListResult result;

            try
            {
                await using ClickHouseConnection connection = new ClickHouseConnection(BuildConnectionString(connectTo));
                await connection.OpenAsync(cancellationToken);

                await using ClickHouseCommand command = connection.CreateCommand(
                    "SELECT name FROM system.databases WHERE name NOT IN ('system', 'INFORMATION_SCHEMA', 'information_schema') ORDER BY name");
                await using ClickHouseDataReader reader = (ClickHouseDataReader)await command.ExecuteReaderAsync(cancellationToken);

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

        /// <summary>Runs one statement, adds its result set (if any) and returns its written rows.</summary>
        private static async Task<long> ExecuteStatementAsync(ClickHouseConnection connection, string connectionString,
            string statement, List<ResultTable> tables, CancellationToken cancellationToken)
        {
            string queryId = Guid.NewGuid().ToString("N");

            await using ClickHouseCommand command = connection.CreateCommand(statement);
            command.QueryId = queryId;

            // Closing the HTTP request does not reliably stop the query on the server: kill it explicitly.
            await using CancellationTokenRegistration registration = cancellationToken.Register(
                () => _ = KillQueryAsync(connectionString, queryId));

            await using (ClickHouseDataReader reader = (ClickHouseDataReader)await command.ExecuteReaderAsync(cancellationToken))
            {
                if (reader.FieldCount > 0)
                {
                    tables.Add(await ReadTableAsync(reader, cancellationToken));
                }
            }

            long writtenRows = command.QueryStats?.WrittenRows ?? 0;

            return writtenRows;
        }

        private static async Task<ResultTable> ReadTableAsync(ClickHouseDataReader reader, CancellationToken cancellationToken)
        {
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
                    row[columns[i]] = reader.IsDBNull(i) ? null : ClickHouseValueConverter.Convert(reader.GetValue(i));
                }
                rows.Add(row);
            }

            // Keep empty result sets so the Nth SELECT always maps to Tables[N] on every database
            ResultTable table = new ResultTable { Columns = columns, Rows = rows };

            return table;
        }

        /// <summary>Best effort: a failure to kill only means the query runs to its end on the server.</summary>
        private static async Task KillQueryAsync(string connectionString, string queryId)
        {
            try
            {
                using CancellationTokenSource timeout = new CancellationTokenSource(KillTimeout);
                await using ClickHouseConnection connection = new ClickHouseConnection(connectionString);
                await connection.OpenAsync(timeout.Token);
                await using ClickHouseCommand command = connection.CreateCommand($"KILL QUERY WHERE query_id = '{queryId}' ASYNC");
                await command.ExecuteNonQueryAsync(timeout.Token);
            }
            catch (Exception)
            {
                // Ignored on purpose (see summary).
            }
        }

        private static string BuildConnectionString(Database database)
        {
            Server server = database.Server;
            ClickHouseConnectionStringBuilder builder = new ClickHouseConnectionStringBuilder
            {
                Host = server.HostName,
                Port = (ushort)server.Port,
                Protocol = HttpsPorts.Contains(server.Port) ? "https" : "http",
                Database = database.DatabaseName,
                Username = string.IsNullOrWhiteSpace(database.Username) ? server.DefaultUserName ?? "default" : database.Username,
                Password = string.IsNullOrWhiteSpace(database.Password) ? server.DefaultPassword ?? "" : database.Password
            };

            return builder.ConnectionString;
        }
    }
}
