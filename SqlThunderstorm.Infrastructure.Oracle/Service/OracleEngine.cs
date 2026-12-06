using Oracle.ManagedDataAccess.Client;
using SqlThunderstorm.Domain.Entities;
using SqlThunderstorm.Domain.Services;
using System.Diagnostics;

namespace SqlThunderstorm.Infrastructure.Oracle.Service
{
    /// <summary>
    /// Oracle implementation of <see cref="ISqlEngine"/> (official managed ODP.NET, no Oracle client needed).
    /// Oracle runs one statement per command, so the script is split like SQL*Plus does
    /// (<see cref="OracleScriptSplitter"/>) and the statements run in order on one connection, each one committed
    /// (ODP.NET autocommit): the first failing statement stops the script, the previous ones stay committed.
    /// The database name is a service name, optionally followed by <c>/SCHEMA</c> (<see cref="OracleTarget"/>).
    /// </summary>
    public sealed class OracleEngine : ISqlEngine
    {
        /// <summary>ORA-01013: user requested cancel of current operation.</summary>
        private const int CancelledErrorNumber = 1013;

        /// <summary>Listing databases is interactive (Settings page): fail fast on an unreachable server.</summary>
        private const int ListConnectTimeoutSeconds = 10;

        public DatabaseEngine Engine => DatabaseEngine.Oracle;

        public async Task<DataResult> ExecuteAsync(string script, Database database, CancellationToken cancellationToken)
        {
            OracleTarget target = OracleTarget.Parse(database.DatabaseName);
            IReadOnlyList<string> statements = OracleScriptSplitter.Split(script);

            List<ResultTable> tables = [];
            int recordsAffected = 0;
            bool hasRecordsAffected = false;
            string? errorMessage = null;
            int statementNumber = 0;
            Stopwatch stopwatch = new Stopwatch();

            // A failing database (connection or SQL error) is reported in its own result instead of
            // aborting the whole run: the other databases and the following files keep executing.
            try
            {
                await using OracleConnection connection = new OracleConnection(BuildConnectionString(database, target));
                await connection.OpenAsync(cancellationToken);

                if (target.Schema is not null)
                {
                    await using OracleCommand schemaCommand = new OracleCommand(
                        $"ALTER SESSION SET CURRENT_SCHEMA = {OracleTarget.QuoteIdentifier(target.Schema)}", connection);
                    await schemaCommand.ExecuteNonQueryAsync(cancellationToken);
                }

                stopwatch.Start();

                foreach (string statement in statements)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    statementNumber++;

                    int? affected = await ExecuteStatementAsync(connection, statement, tables, cancellationToken);
                    if (affected.HasValue)
                    {
                        recordsAffected += affected.Value;
                        hasRecordsAffected = true;
                    }
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException && cancellationToken.IsCancellationRequested)
            {
                // The statement stopped by OracleCommand.Cancel surfaces as ORA-01013
                throw new OperationCanceledException(ex.Message, ex, cancellationToken);
            }
            catch (OracleException ex) when (ex.Number == CancelledErrorNumber)
            {
                throw new OperationCanceledException(ex.Message, ex, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                errorMessage = statements.Count > 1 ? $"Statement {statementNumber}: {ex.Message}" : ex.Message;
                tables.Clear();
                hasRecordsAffected = false;
            }

            stopwatch.Stop();

            DataResult dataResult = new DataResult
            {
                Database = database,
                Tables = tables,
                RecordsAffected = hasRecordsAffected ? recordsAffected : null,
                Duration = stopwatch.Elapsed,
                ErrorMessage = errorMessage
            };

            return dataResult;
        }

        /// <summary>
        /// Schemas of the service (users of <c>all_users</c> not maintained by Oracle: SYS, SYSTEM, XDB… excluded),
        /// returned as <c>SERVICE/SCHEMA</c>. A SQL Thunderstorm database on Oracle names a service, so the service to
        /// connect to must be given: there is no server-wide catalog to list before connecting to one.
        /// </summary>
        public async Task<DatabaseListResult> ListDatabasesAsync(Server server, string? serviceName, CancellationToken cancellationToken)
        {
            DatabaseListResult result;
            string service = OracleTarget.Parse(serviceName ?? "").ServiceName;

            if (service.Length == 0)
            {
                result = DatabaseListResult.Failure("Enter the service name to connect to (e.g. FREEPDB1) to list its schemas");
            }
            else
            {
                OracleTarget target = new OracleTarget { ServiceName = service, Schema = null };
                Database connectTo = new Database { Server = server, DatabaseName = service, Username = null, Password = null };
                OracleConnectionStringBuilder builder = new OracleConnectionStringBuilder(BuildConnectionString(connectTo, target))
                {
                    ConnectionTimeout = ListConnectTimeoutSeconds
                };

                try
                {
                    await using OracleConnection connection = new OracleConnection(builder.ConnectionString);
                    await connection.OpenAsync(cancellationToken);

                    await using OracleCommand command = new OracleCommand(
                        "SELECT username FROM all_users WHERE oracle_maintained = 'N' ORDER BY username", connection);
                    await using OracleDataReader reader = (OracleDataReader)await command.ExecuteReaderAsync(cancellationToken);

                    List<string> databases = [];
                    while (await reader.ReadAsync(cancellationToken))
                    {
                        databases.Add(OracleTarget.Format(service, reader.GetString(0)));
                    }

                    result = DatabaseListResult.Success(databases);
                }
                catch (Exception ex) when (ex is not OperationCanceledException && !cancellationToken.IsCancellationRequested)
                {
                    result = DatabaseListResult.Failure(ex.Message);
                }
            }

            return result;
        }

        /// <summary>
        /// Runs one statement and adds its result sets: the rows of a query, or the implicit results of a PL/SQL
        /// block (<c>DBMS_SQL.RETURN_RESULT</c>). Returns the rows changed by an INSERT/UPDATE/DELETE/MERGE, null otherwise.
        /// </summary>
        private static async Task<int?> ExecuteStatementAsync(OracleConnection connection, string statement,
            List<ResultTable> tables, CancellationToken cancellationToken)
        {
            int? recordsAffected = null;

            await using OracleCommand command = new OracleCommand(statement, connection);

            // Whole CLOB/NCLOB/BLOB and LONG values in the first round trip (no LOB locators to read later)
            command.InitialLOBFetchSize = -1;
            command.InitialLONGFetchSize = -1;

            // Cancel() is thread-safe: the server stops the statement, which then fails with ORA-01013
            await using CancellationTokenRegistration registration = cancellationToken.Register(command.Cancel);

            await using (OracleDataReader reader = (OracleDataReader)await command.ExecuteReaderAsync(cancellationToken))
            {
                bool isQuery = reader.FieldCount > 0;

                do
                {
                    if (reader.FieldCount > 0)
                    {
                        tables.Add(await ReadTableAsync(reader, cancellationToken));
                    }
                }
                while (await reader.NextResultAsync(cancellationToken));

                // -1 for queries, DDL and PL/SQL blocks
                if (!isQuery && reader.RecordsAffected >= 0)
                {
                    recordsAffected = reader.RecordsAffected;
                }
            }

            return recordsAffected;
        }

        private static async Task<ResultTable> ReadTableAsync(OracleDataReader reader, CancellationToken cancellationToken)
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
                    // Duplicate column names (SELECT 1, 1 FROM dual): the last one wins, as with SQL Server
                    row[columns[i]] = reader.IsDBNull(i) ? null : OracleValueConverter.Convert(ReadValue(reader, i));
                }
                rows.Add(row);
            }

            // Keep empty result sets so the Nth SELECT always maps to Tables[N] on every database
            ResultTable table = new ResultTable { Columns = columns, Rows = rows };

            return table;
        }

        /// <summary>
        /// The .NET value of the column, except where it would lose information: TIMESTAMP WITH [LOCAL] TIME ZONE keeps
        /// its offset, INTERVAL YEAR TO MONTH is its Oracle text (<c>+01-02</c>) instead of a month count. A value
        /// .NET cannot hold (a NUMBER beyond <see cref="decimal"/>, e.g. <c>1/3</c>) is read as its exact Oracle text,
        /// anything else unreadable is shown as text instead of failing the whole result.
        /// </summary>
        private static object ReadValue(OracleDataReader reader, int ordinal)
        {
            string typeName = reader.GetDataTypeName(ordinal);
            object? value;

            try
            {
                value = typeName switch
                {
                    "TimeStampTZ" => reader.GetDateTimeOffset(ordinal),
                    "IntervalYM" => reader.GetOracleIntervalYM(ordinal).ToString(),
                    _ => reader.GetValue(ordinal)
                };
            }
            catch (Exception ex) when (ex is InvalidCastException or OverflowException or FormatException or NotSupportedException or ArgumentException)
            {
                value = ReadProviderValue(reader, ordinal) ?? $"({typeName}: {ex.Message})";
            }

            return value;
        }

        /// <summary>The ODP.NET type of the value (e.g. <c>OracleDecimal</c>, exact) as text, or null if unreadable too.</summary>
        private static string? ReadProviderValue(OracleDataReader reader, int ordinal)
        {
            string? text;

            try
            {
                text = reader.GetOracleValue(ordinal)?.ToString();
            }
            catch (Exception)
            {
                text = null;
            }

            return text;
        }

        private static string BuildConnectionString(Database database, OracleTarget target)
        {
            Server server = database.Server;
            OracleConnectionStringBuilder builder = new OracleConnectionStringBuilder
            {
                // EZConnect: host:port/service_name
                DataSource = $"{server.HostName}:{server.Port}/{target.ServiceName}",
                UserID = string.IsNullOrWhiteSpace(database.Username) ? server.DefaultUserName ?? "system" : database.Username,
                Password = string.IsNullOrWhiteSpace(database.Password) ? server.DefaultPassword : database.Password,
                // ODP.NET does not reset a pooled session: ALTER SESSION (current schema, NLS…), package state and
                // temporary data of one run would leak into the next one, possibly on another database. One fresh
                // session per run, like the other engines (MySqlConnector and Npgsql reset their pooled connections).
                Pooling = false
            };

            return builder.ConnectionString;
        }
    }
}
