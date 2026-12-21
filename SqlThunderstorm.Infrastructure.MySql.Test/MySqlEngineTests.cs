using SqlThunderstorm.Domain.Entities;
using SqlThunderstorm.Domain.Services;
using SqlThunderstorm.Infrastructure.MySql.Service;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;

namespace SqlThunderstorm.Infrastructure.MySql.Test
{
    /// <summary>
    /// Integration tests for <see cref="SqlService"/> with <see cref="MySqlEngine"/>. They require the MySQL dev
    /// container (docker compose up -d mysql-dev) with the DbInventory_* databases created by
    /// docker/mysql/init.sql. Address from TEST_MYSQL_HOST/PORT (default localhost:13306).
    /// </summary>
    public class MySqlEngineTests
    {
        private const string UserName = "sqlthunderstorm";
        private static readonly string Password = Environment.GetEnvironmentVariable("MYSQL_PASSWORD") ?? "P@ssword?2026-1234";
        private static readonly string Host = Environment.GetEnvironmentVariable("TEST_MYSQL_HOST") ?? "localhost";
        private static readonly int Port = int.TryParse(Environment.GetEnvironmentVariable("TEST_MYSQL_PORT"), out int port) ? port : 13306;

        private static SqlService CreateService() => new SqlService([new MySqlEngine()]);

        private static Database CreateDatabase(string databaseName, string? password = null) => new()
        {
            Server = new Server
            {
                Engine = DatabaseEngine.MySql,
                HostName = Host,
                Port = Port,
                DefaultUserName = UserName,
                DefaultPassword = Password
            },
            DatabaseName = databaseName,
            Username = null,
            Password = password
        };

        private static async Task<DataResult> RunAsync(string script, string databaseName = "DbInventory_One")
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
            Assert.Equal(["Id", "Name", "Price", "Stock"], table.Columns);
            Assert.Equal(3, table.Rows.Count);
            Assert.Equal("Product A", table.Rows[0]["Name"]);
            Assert.Equal(19.99m, Convert.ToDecimal(table.Rows[0]["Price"], CultureInfo.InvariantCulture));
            Assert.Null(dataResult.RecordsAffected);
        }

        [Fact]
        public async Task ExecuteSqlAsync_SeveralStatements_ReturnsOneTablePerSelectInOrder()
        {
            DataResult dataResult = await RunAsync(
                "SELECT COUNT(*) AS c FROM Products; SELECT * FROM Products WHERE Id = 0; SELECT 'x;y' AS s; SET @v = 7; SELECT @v AS v");

            Assert.Null(dataResult.ErrorMessage);
            Assert.Equal(4, dataResult.Tables.Count);
            Assert.Equal(3L, dataResult.Tables[0].Rows[0]["c"]);
            Assert.Empty(dataResult.Tables[1].Rows);
            Assert.Equal("x;y", dataResult.Tables[2].Rows[0]["s"]);
            Assert.Equal(7L, dataResult.Tables[3].Rows[0]["v"]);
        }

        [Fact]
        public async Task ExecuteSqlAsync_Modifications_ReportRecordsAffected()
        {
            DataResult dataResult = await RunAsync(
                "CREATE TEMPORARY TABLE t (a int); INSERT INTO t VALUES (1), (2), (3); UPDATE t SET a = a + 1 WHERE a > 1; SELECT * FROM t");

            Assert.Null(dataResult.ErrorMessage);
            Assert.Equal(3, Assert.Single(dataResult.Tables).Rows.Count);
            Assert.Equal(5, dataResult.RecordsAffected);
        }

        [Fact]
        public async Task ExecuteSqlAsync_SpecialTypes_AreConverted()
        {
            DataResult dataResult = await RunAsync(
                "SET SESSION sql_mode = ''; " +
                "SELECT x'01FF' AS b, CAST('{\"k\": 1}' AS JSON) AS j, CAST('12345678901234567890123456789012345.5' AS DECIMAL(65, 1)) AS huge, " +
                "CAST('-838:59:59' AS TIME) AS t, CAST('0000-00-00 00:00:00' AS DATETIME) AS zero, CAST('2026-11-23 10:00:00' AS DATETIME) AS dt, " +
                "18446744073709551615 AS u, UUID_TO_BIN('00000000-0000-0000-0000-000000000001') AS id");

            Assert.Null(dataResult.ErrorMessage);
            Dictionary<string, object?> row = Assert.Single(Assert.Single(dataResult.Tables).Rows);
            Assert.Equal("0x01FF", row["b"]);
            Assert.Equal("{\"k\": 1}", row["j"]);
            Assert.Equal("12345678901234567890123456789012345.5", row["huge"]);
            Assert.Equal(-new TimeSpan(838, 59, 59), row["t"]);
            Assert.Equal("0000-00-00 00:00:00", row["zero"]);
            Assert.Equal(new DateTime(2026, 11, 23, 10, 0, 0), row["dt"]);
            Assert.Equal(ulong.MaxValue, row["u"]);
            Assert.Equal("0x00000000000000000000000000000001", row["id"]);
        }

        [Fact]
        public async Task ExecuteSqlAsync_FailingStatement_ReportsTheErrorAndKeepsThePreviousStatements()
        {
            string table = $"qs_test_{Guid.NewGuid():N}";

            DataResult failed = await RunAsync($"CREATE TABLE {table} (a int); SELECT * FROM DoesNotExist");
            DataResult check = await RunAsync($"SELECT COUNT(*) AS c FROM information_schema.TABLES WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = '{table}'; DROP TABLE {table}");

            Assert.NotNull(failed.ErrorMessage);
            Assert.Contains("DoesNotExist", failed.ErrorMessage);
            Assert.Empty(failed.Tables);
            Assert.Null(check.ErrorMessage);
            Assert.Equal(1L, check.Tables[0].Rows[0]["c"]);
        }

        [Fact]
        public async Task ExecuteSqlAsync_WrongPassword_ReturnsErrorInsteadOfThrowing()
        {
            DataResult[] dataResults = await CreateService().ExecuteSqlAsync(
                "SELECT 1", [CreateDatabase("DbInventory_One", "wrong-password")], CancellationToken.None);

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
                [CreateDatabase("DbInventory_One"), CreateDatabase("DbInventory_Two")], CancellationToken.None);

            Assert.Equal(2, received.Count);
            Assert.Equal(["DbInventory_One", "DbInventory_Two"],
                dataResults.Select(r => (string)r.Tables[0].Rows[0]["DatabaseName"]!).Order().ToArray());
        }

        [Fact]
        public async Task ExecuteSqlAsync_Cancelled_ThrowsAndStopsTheQueryOnTheServer()
        {
            string marker = $"qs_cancel_{Guid.NewGuid():N}";
            using CancellationTokenSource cancellationTokenSource = new(TimeSpan.FromMilliseconds(1500));

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => CreateService().ExecuteSqlAsync(
                $"SELECT SLEEP(30), '{marker}'", [CreateDatabase("DbInventory_One")], cancellationTokenSource.Token));

            // KILL QUERY is asynchronous: give the server a few seconds to stop the query.
            Stopwatch stopwatch = Stopwatch.StartNew();
            long running;
            do
            {
                await Task.Delay(250, TestContext.Current.CancellationToken);
                DataResult check = await RunAsync(
                    $"SELECT COUNT(*) AS c FROM information_schema.PROCESSLIST WHERE INFO LIKE '%{marker}%' AND INFO NOT LIKE '%PROCESSLIST%'");
                running = (long)check.Tables[0].Rows[0]["c"]!;
            }
            while (running > 0 && stopwatch.Elapsed < TimeSpan.FromSeconds(10));

            Assert.Equal(0L, running);
        }

        // ---------------------------------------------------------------- ListDatabasesAsync

        [Fact]
        public async Task ListDatabasesAsync_ListsTheUserDatabasesWithoutTheSystemOnes()
        {
            DatabaseListResult result = await CreateService().ListDatabasesAsync(CreateDatabase("").Server, null, CancellationToken.None);

            Assert.Null(result.ErrorMessage);
            Assert.Contains("DbInventory_One", result.Databases);
            Assert.Contains("DbInventory_Two", result.Databases);
            foreach (string systemDatabase in new[] { "information_schema", "mysql", "performance_schema", "sys" })
            {
                Assert.DoesNotContain(systemDatabase, result.Databases, StringComparer.OrdinalIgnoreCase);
            }
            Assert.Equal(result.Databases.Order(StringComparer.OrdinalIgnoreCase), result.Databases);
        }

        [Fact]
        public async Task ListDatabasesAsync_ReportsAConnectionErrorInsteadOfThrowing()
        {
            Server server = CreateDatabase("").Server;
            Server wrongPassword = new Server
            {
                Engine = server.Engine,
                HostName = server.HostName,
                Port = server.Port,
                DefaultUserName = server.DefaultUserName,
                DefaultPassword = "wrong-password"
            };

            DatabaseListResult result = await CreateService().ListDatabasesAsync(wrongPassword, null, CancellationToken.None);

            Assert.NotNull(result.ErrorMessage);
            Assert.Empty(result.Databases);
        }

    }
}
