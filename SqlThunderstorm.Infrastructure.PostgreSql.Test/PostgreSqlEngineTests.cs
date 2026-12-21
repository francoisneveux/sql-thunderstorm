using SqlThunderstorm.Domain.Entities;
using SqlThunderstorm.Domain.Services;
using SqlThunderstorm.Infrastructure.PostgreSql.Service;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;

namespace SqlThunderstorm.Infrastructure.PostgreSql.Test
{
    /// <summary>
    /// Integration tests for <see cref="SqlService"/> with <see cref="PostgreSqlEngine"/>. They require the
    /// PostgreSQL dev container (docker compose up -d postgresql-dev) with the DbCatalog_* databases created
    /// by docker/postgresql/init.sql. Address from TEST_POSTGRESQL_HOST/PORT (default localhost:15432).
    /// </summary>
    public class PostgreSqlEngineTests
    {
        private const string UserName = "sqlthunderstorm";
        private static readonly string Password = Environment.GetEnvironmentVariable("POSTGRES_PASSWORD") ?? "P@ssword?2026-1234";
        private static readonly string Host = Environment.GetEnvironmentVariable("TEST_POSTGRESQL_HOST") ?? "localhost";
        private static readonly int Port = int.TryParse(Environment.GetEnvironmentVariable("TEST_POSTGRESQL_PORT"), out int port) ? port : 15432;

        private static SqlService CreateService() => new SqlService([new PostgreSqlEngine()]);

        private static Database CreateDatabase(string databaseName, string? password = null) => new()
        {
            Server = new Server
            {
                Engine = DatabaseEngine.PostgreSql,
                HostName = Host,
                Port = Port,
                DefaultUserName = UserName,
                DefaultPassword = Password
            },
            DatabaseName = databaseName,
            Username = null,
            Password = password
        };

        private static async Task<DataResult> RunAsync(string script, string databaseName = "DbCatalog_One")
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
            Assert.Equal(["id", "name", "price", "stock"], table.Columns);
            Assert.Equal(3, table.Rows.Count);
            Assert.Equal("Product A", table.Rows[0]["name"]);
            Assert.Equal(19.99m, Convert.ToDecimal(table.Rows[0]["price"], CultureInfo.InvariantCulture));
            Assert.Null(dataResult.RecordsAffected);
        }

        [Fact]
        public async Task ExecuteSqlAsync_SeveralStatements_ReturnsOneTablePerSelectInOrder()
        {
            DataResult dataResult = await RunAsync(
                "SELECT count(*) AS c FROM Products; SELECT * FROM Products WHERE Id = 0; SELECT 'x;y' AS s; SELECT $$a;b$$ AS d");

            Assert.Null(dataResult.ErrorMessage);
            Assert.Equal(4, dataResult.Tables.Count);
            Assert.Equal(3L, dataResult.Tables[0].Rows[0]["c"]);
            Assert.Empty(dataResult.Tables[1].Rows);
            Assert.Equal("x;y", dataResult.Tables[2].Rows[0]["s"]);
            Assert.Equal("a;b", dataResult.Tables[3].Rows[0]["d"]);
        }

        [Fact]
        public async Task ExecuteSqlAsync_Modifications_ReportRecordsAffected()
        {
            DataResult dataResult = await RunAsync(
                "CREATE TEMP TABLE t (a int); INSERT INTO t VALUES (1), (2), (3); UPDATE t SET a = a + 1 WHERE a > 1; SELECT * FROM t");

            Assert.Null(dataResult.ErrorMessage);
            Assert.Equal(3, Assert.Single(dataResult.Tables).Rows.Count);
            Assert.Equal(5, dataResult.RecordsAffected);
        }

        [Fact]
        public async Task ExecuteSqlAsync_SpecialTypes_AreConvertedToText()
        {
            DataResult dataResult = await RunAsync(
                "SELECT ARRAY[1, 2] AS arr, '{\"k\": 1}'::jsonb AS j, '10.0.0.1'::inet AS ip, '\\x01ff'::bytea AS b, " +
                "B'101' AS bits, interval '1 month 2 days' AS iv, interval '3 hours' AS short_iv, " +
                "12345678901234567890123456789012345.5::numeric AS huge, 'NaN'::numeric AS nan_num, 0.000012345678901234567890123456789::numeric AS tiny, 'NaN'::float8 AS nan, " +
                "'00000000-0000-0000-0000-000000000001'::uuid AS id, int4range(1, 5) AS r");

            Assert.Null(dataResult.ErrorMessage);
            Dictionary<string, object?> row = Assert.Single(Assert.Single(dataResult.Tables).Rows);
            Assert.Equal("[1,2]", row["arr"]);
            Assert.Equal("{\"k\": 1}", row["j"]);
            Assert.Equal("10.0.0.1", row["ip"]);
            Assert.Equal("\\x01ff", row["b"]);
            Assert.Equal("101", row["bits"]);
            Assert.Equal("1 mon 2 days", row["iv"]);
            Assert.Equal(TimeSpan.FromHours(3), row["short_iv"]);
            Assert.Equal("12345678901234567890123456789012345.5", row["huge"]);
            Assert.Equal("NaN", row["nan_num"]);
            Assert.Equal("0.000012345678901234567890123456789", row["tiny"]);
            Assert.Equal("NaN", row["nan"]);
            Assert.Equal(Guid.Parse("00000000-0000-0000-0000-000000000001"), row["id"]);
            Assert.Equal("[1,5)", row["r"]);
        }

        [Fact]
        public async Task ExecuteSqlAsync_FailingStatement_ReportsTheErrorAndRollsTheScriptBack()
        {
            string table = $"qs_test_{Guid.NewGuid():N}";

            DataResult failed = await RunAsync($"CREATE TABLE {table} (a int); SELECT * FROM DoesNotExist");
            DataResult check = await RunAsync($"SELECT to_regclass('{table}')::text AS t");

            Assert.NotNull(failed.ErrorMessage);
            Assert.Contains("doesnotexist", failed.ErrorMessage);
            Assert.Empty(failed.Tables);
            Assert.Null(check.Tables[0].Rows[0]["t"]);
        }

        [Fact]
        public async Task ExecuteSqlAsync_WrongPassword_ReturnsErrorInsteadOfThrowing()
        {
            DataResult[] dataResults = await CreateService().ExecuteSqlAsync(
                "SELECT 1", [CreateDatabase("DbCatalog_One", "wrong-password")], CancellationToken.None);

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
                [CreateDatabase("DbCatalog_One"), CreateDatabase("DbCatalog_Two")], CancellationToken.None);

            Assert.Equal(2, received.Count);
            Assert.Equal(["DbCatalog_One", "DbCatalog_Two"],
                dataResults.Select(r => (string)r.Tables[0].Rows[0]["databasename"]!).Order().ToArray());
        }

        [Fact]
        public async Task ExecuteSqlAsync_Cancelled_ThrowsAndStopsTheQueryOnTheServer()
        {
            string marker = $"qs_cancel_{Guid.NewGuid():N}";
            using CancellationTokenSource cancellationTokenSource = new(TimeSpan.FromMilliseconds(1500));

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => CreateService().ExecuteSqlAsync(
                $"SELECT pg_sleep(30), '{marker}'", [CreateDatabase("DbCatalog_One")], cancellationTokenSource.Token));

            // The cancel request is asynchronous: give the server a few seconds to stop the query.
            Stopwatch stopwatch = Stopwatch.StartNew();
            long running;
            do
            {
                await Task.Delay(250, TestContext.Current.CancellationToken);
                DataResult check = await RunAsync(
                    $"SELECT count(*) AS c FROM pg_stat_activity WHERE state = 'active' AND query LIKE '%{marker}%' AND query NOT LIKE '%pg_stat_activity%'");
                running = (long)check.Tables[0].Rows[0]["c"]!;
            }
            while (running > 0 && stopwatch.Elapsed < TimeSpan.FromSeconds(10));

            Assert.Equal(0L, running);
        }

        // ---------------------------------------------------------------- ListDatabasesAsync

        [Fact]
        public async Task ListDatabasesAsync_ListsTheUserDatabasesWithoutTheSystemOnes()
        {
            DatabaseListResult result = await CreateService().ListDatabasesAsync(CreateDatabase("postgres").Server, null, CancellationToken.None);

            Assert.Null(result.ErrorMessage);
            Assert.Contains("DbCatalog_One", result.Databases);
            Assert.Contains("DbCatalog_Two", result.Databases);
            foreach (string systemDatabase in new[] { "template0", "template1" })
            {
                Assert.DoesNotContain(systemDatabase, result.Databases, StringComparer.OrdinalIgnoreCase);
            }
            Assert.Equal(result.Databases.Order(StringComparer.OrdinalIgnoreCase), result.Databases);
        }

        [Fact]
        public async Task ListDatabasesAsync_ReportsAConnectionErrorInsteadOfThrowing()
        {
            Server server = CreateDatabase("postgres").Server;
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
