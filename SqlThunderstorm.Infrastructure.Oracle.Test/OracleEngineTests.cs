using SqlThunderstorm.Domain.Entities;
using SqlThunderstorm.Domain.Services;
using SqlThunderstorm.Infrastructure.Oracle.Service;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;

namespace SqlThunderstorm.Infrastructure.Oracle.Test
{
    /// <summary>
    /// Integration tests for <see cref="SqlService"/> with <see cref="OracleEngine"/>. They require the Oracle dev
    /// container (docker compose up -d oracle-dev) with the DBORDERS_* schemas created by docker/oracle/init.sql.
    /// Address from TEST_ORACLE_HOST/PORT (default localhost:11521).
    /// </summary>
    public class OracleEngineTests
    {
        private const string UserName = "sqlthunderstorm";
        private const string DatabaseOne = "FREEPDB1/DBORDERS_ONE";
        private static readonly string Password = Environment.GetEnvironmentVariable("ORACLE_PASSWORD") ?? "P@ssword?2026-1234";
        private static readonly string Host = Environment.GetEnvironmentVariable("TEST_ORACLE_HOST") ?? "localhost";
        private static readonly int Port = int.TryParse(Environment.GetEnvironmentVariable("TEST_ORACLE_PORT"), out int port) ? port : 11521;

        private static SqlService CreateService() => new SqlService([new OracleEngine()]);

        private static Database CreateDatabase(string databaseName, string? password = null) => new()
        {
            Server = new Server
            {
                Engine = DatabaseEngine.Oracle,
                HostName = Host,
                Port = Port,
                DefaultUserName = UserName,
                DefaultPassword = Password
            },
            DatabaseName = databaseName,
            Username = null,
            Password = password
        };

        private static async Task<DataResult> RunAsync(string script, string databaseName = DatabaseOne)
        {
            DataResult[] dataResults = await CreateService().ExecuteSqlAsync(script, [CreateDatabase(databaseName)], CancellationToken.None);

            return Assert.Single(dataResults);
        }

        [Fact]
        public async Task ExecuteSqlAsync_SelectsRowsFromProductsTable()
        {
            DataResult dataResult = await RunAsync("SELECT * FROM Products ORDER BY Id");

            Assert.Null(dataResult.ErrorMessage);
            ResultTable table = Assert.Single(dataResult.Tables);
            Assert.Equal(["ID", "NAME", "PRICE", "STOCK"], table.Columns);
            Assert.Equal(3, table.Rows.Count);
            Assert.Equal("Product A", table.Rows[0]["NAME"]);
            Assert.Equal(19.99m, Convert.ToDecimal(table.Rows[0]["PRICE"], CultureInfo.InvariantCulture));
            Assert.Null(dataResult.RecordsAffected);
        }

        [Fact]
        public async Task ExecuteSqlAsync_SeveralStatements_ReturnsOneTablePerQueryInOrder()
        {
            DataResult dataResult = await RunAsync(
                "SELECT COUNT(*) AS c FROM Products;\n" +
                "SELECT * FROM Products WHERE Id = 0;\n" +
                "SELECT 'x;y' AS s FROM dual;\n" +
                "DECLARE\n  c SYS_REFCURSOR;\nBEGIN\n  OPEN c FOR SELECT 7 AS v FROM dual;\n  DBMS_SQL.RETURN_RESULT(c);\nEND;\n/\n" +
                "SELECT SYS_CONTEXT('USERENV', 'CURRENT_SCHEMA') AS sch FROM dual");

            Assert.Null(dataResult.ErrorMessage);
            Assert.Equal(5, dataResult.Tables.Count);
            Assert.Equal(3m, dataResult.Tables[0].Rows[0]["C"]);
            Assert.Empty(dataResult.Tables[1].Rows);
            Assert.Equal("x;y", dataResult.Tables[2].Rows[0]["S"]);
            Assert.Equal(7m, dataResult.Tables[3].Rows[0]["V"]);
            Assert.Equal("DBORDERS_ONE", dataResult.Tables[4].Rows[0]["SCH"]);
        }

        [Fact]
        public async Task ExecuteSqlAsync_Modifications_ReportRecordsAffected()
        {
            string table = $"qs_test_{Guid.NewGuid():N}"[..30];

            DataResult dataResult = await RunAsync(
                $"CREATE TABLE {table} (a NUMBER); INSERT INTO {table} VALUES (1), (2), (3); UPDATE {table} SET a = a + 1 WHERE a > 1; " +
                $"BEGIN DELETE FROM {table} WHERE 1 = 0; END;\n/\nSELECT * FROM {table}; DROP TABLE {table} PURGE");

            Assert.Null(dataResult.ErrorMessage);
            Assert.Equal(3, Assert.Single(dataResult.Tables).Rows.Count);
            Assert.Equal(5, dataResult.RecordsAffected);
        }

        [Fact]
        public async Task ExecuteSqlAsync_SpecialTypes_AreConverted()
        {
            DataResult dataResult = await RunAsync(
                "SELECT 1/3 AS third, 12345678901234567890123456789012345678 AS huge, HEXTORAW('01FF') AS b, " +
                "TO_TIMESTAMP_TZ('2026-11-24 10:00:00 +02:00', 'YYYY-MM-DD HH24:MI:SS TZH:TZM') AS tz, " +
                "INTERVAL '1-2' YEAR TO MONTH AS ym, INTERVAL '3 04:05:06' DAY TO SECOND AS ds, " +
                "DATE '2026-11-24' AS d, BINARY_DOUBLE_NAN AS nan, TO_CLOB('long text') AS cl, TRUE AS bo, " +
                "VECTOR('[1.5, 2]', 2, FLOAT32) AS v, JSON('{\"k\": 1}') AS j FROM dual");

            Assert.Null(dataResult.ErrorMessage);
            Dictionary<string, object?> row = Assert.Single(Assert.Single(dataResult.Tables).Rows);
            Assert.Equal("0.3333333333333333333333333333333333333333", row["THIRD"]);
            Assert.Equal("12345678901234567890123456789012345678", row["HUGE"]);
            Assert.Equal("01FF", row["B"]);
            Assert.Equal(new DateTimeOffset(2026, 11, 24, 10, 0, 0, TimeSpan.FromHours(2)), row["TZ"]);
            Assert.Equal("+01-02", row["YM"]);
            Assert.Equal(new TimeSpan(3, 4, 5, 6), row["DS"]);
            Assert.Equal(new DateTime(2026, 11, 24), row["D"]);
            Assert.Equal("NaN", row["NAN"]);
            Assert.Equal("long text", row["CL"]);
            Assert.Equal(true, row["BO"]);
            Assert.Equal("[1.5,2]", row["V"]);
            Assert.Equal("{\"k\":1}", row["J"]);
        }

        [Fact]
        public async Task ExecuteSqlAsync_FailingStatement_ReportsTheErrorAndKeepsThePreviousStatements()
        {
            string table = $"qs_test_{Guid.NewGuid():N}"[..30];

            DataResult failed = await RunAsync($"CREATE TABLE {table} (a NUMBER); SELECT * FROM DoesNotExist");
            DataResult check = await RunAsync(
                $"SELECT COUNT(*) AS c FROM all_tables WHERE owner = 'DBORDERS_ONE' AND table_name = UPPER('{table}'); DROP TABLE {table} PURGE");

            Assert.NotNull(failed.ErrorMessage);
            Assert.StartsWith("Statement 2: ", failed.ErrorMessage);
            Assert.Contains("ORA-00942", failed.ErrorMessage);
            Assert.Empty(failed.Tables);
            Assert.Null(check.ErrorMessage);
            Assert.Equal(1m, check.Tables[0].Rows[0]["C"]);
        }

        [Fact]
        public async Task ExecuteSqlAsync_ServiceNameOnly_UsesTheUserSchema()
        {
            DataResult dataResult = await RunAsync("SELECT SYS_CONTEXT('USERENV', 'CURRENT_SCHEMA') AS sch FROM dual", "FREEPDB1");

            Assert.Null(dataResult.ErrorMessage);
            Assert.Equal("SQLTHUNDERSTORM", dataResult.Tables[0].Rows[0]["SCH"]);
        }

        [Fact]
        public async Task ExecuteSqlAsync_UnknownSchemaOrService_ReturnsErrorInsteadOfThrowing()
        {
            DataResult unknownSchema = await RunAsync("SELECT 1 FROM dual", "FREEPDB1/NO_SUCH_SCHEMA");
            DataResult unknownService = await RunAsync("SELECT 1 FROM dual", "NO_SUCH_SERVICE");

            Assert.NotNull(unknownSchema.ErrorMessage);
            Assert.NotNull(unknownService.ErrorMessage);
        }

        [Fact]
        public async Task ExecuteSqlAsync_WrongPassword_ReturnsErrorInsteadOfThrowing()
        {
            DataResult[] dataResults = await CreateService().ExecuteSqlAsync(
                "SELECT 1 FROM dual", [CreateDatabase(DatabaseOne, "wrong-password")], CancellationToken.None);

            DataResult dataResult = Assert.Single(dataResults);
            Assert.NotNull(dataResult.ErrorMessage);
        }

        [Fact]
        public async Task ExecuteSqlAsync_SeveralDatabases_RunsOnEachAndRaisesOneEventPerDatabase()
        {
            SqlService sqlService = CreateService();
            ConcurrentBag<DataResult> received = [];
            sqlService.OnResultReceived += (_, args) => received.Add(args.DataResult);

            DataResult[] dataResults = await sqlService.ExecuteSqlAsync("SELECT DatabaseName FROM ServerInfo",
                [CreateDatabase(DatabaseOne), CreateDatabase("FREEPDB1/DBORDERS_TWO")], CancellationToken.None);

            Assert.Equal(2, received.Count);
            Assert.Equal(["DBORDERS_ONE", "DBORDERS_TWO"],
                dataResults.Select(r => (string)r.Tables[0].Rows[0]["DATABASENAME"]!).Order().ToArray());
        }

        [Fact]
        public async Task ExecuteSqlAsync_Cancelled_ThrowsAndStopsTheStatementOnTheServer()
        {
            using CancellationTokenSource cancellationTokenSource = new(TimeSpan.FromMilliseconds(1500));
            Stopwatch stopwatch = Stopwatch.StartNew();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => CreateService().ExecuteSqlAsync(
                "SELECT COUNT(*) FROM all_objects a, all_objects b, all_objects c", [CreateDatabase(DatabaseOne)], cancellationTokenSource.Token));

            // ORA-01013 only comes back once the server has stopped the statement (the query runs for minutes).
            // Not DBMS_SESSION.SLEEP: the server only notices the cancel once the sleep is over.
            Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(15), $"Cancellation took {stopwatch.Elapsed}");
        }

        // ---------------------------------------------------------------- ListDatabasesAsync

        [Fact]
        public async Task ListDatabasesAsync_ListsTheUserDatabasesWithoutTheSystemOnes()
        {
            DatabaseListResult result = await CreateService().ListDatabasesAsync(CreateDatabase(DatabaseOne).Server, "FREEPDB1", CancellationToken.None);

            Assert.Null(result.ErrorMessage);
            Assert.Contains("FREEPDB1/DBORDERS_ONE", result.Databases);
            Assert.Contains("FREEPDB1/DBORDERS_TWO", result.Databases);
            foreach (string systemDatabase in new[] { "FREEPDB1/SYS", "FREEPDB1/SYSTEM", "FREEPDB1/XDB" })
            {
                Assert.DoesNotContain(systemDatabase, result.Databases, StringComparer.OrdinalIgnoreCase);
            }
            Assert.Equal(result.Databases.Order(StringComparer.OrdinalIgnoreCase), result.Databases);
        }

        [Fact]
        public async Task ListDatabasesAsync_ReportsAConnectionErrorInsteadOfThrowing()
        {
            Server server = CreateDatabase(DatabaseOne).Server;
            Server wrongPassword = new Server
            {
                Engine = server.Engine,
                HostName = server.HostName,
                Port = server.Port,
                DefaultUserName = server.DefaultUserName,
                DefaultPassword = "wrong-password"
            };

            DatabaseListResult result = await CreateService().ListDatabasesAsync(wrongPassword, "FREEPDB1", CancellationToken.None);

            Assert.NotNull(result.ErrorMessage);
            Assert.Empty(result.Databases);
        }

        [Fact]
        public async Task ListDatabasesAsync_NeedsAServiceName()
        {
            DatabaseListResult result = await CreateService().ListDatabasesAsync(CreateDatabase(DatabaseOne).Server, " ", CancellationToken.None);

            Assert.Contains("service name", result.ErrorMessage);
            Assert.Empty(result.Databases);
        }

    }
}
