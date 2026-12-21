using SqlThunderstorm.Domain.Entities;
using SqlThunderstorm.Domain.Services;
using SqlThunderstorm.Infrastructure.ClickHouse.Service;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;

namespace SqlThunderstorm.Infrastructure.ClickHouse.Test
{
    /// <summary>
    /// Integration tests for <see cref="SqlService"/> with <see cref="ClickHouseEngine"/>. They require the
    /// ClickHouse dev container (docker compose up -d clickhouse-dev) with the DbAnalytics_* databases created
    /// by docker/clickhouse/init.sql. Address from TEST_CLICKHOUSE_HOST/PORT (default localhost:18123).
    /// </summary>
    public class ClickHouseEngineTests
    {
        private const string UserName = "sqlthunderstorm";
        private static readonly string Password = Environment.GetEnvironmentVariable("CLICKHOUSE_PASSWORD") ?? "P@ssword?2026-1234";
        private static readonly string Host = Environment.GetEnvironmentVariable("TEST_CLICKHOUSE_HOST") ?? "localhost";
        private static readonly int Port = int.TryParse(Environment.GetEnvironmentVariable("TEST_CLICKHOUSE_PORT"), out int port) ? port : 18123;

        private static SqlService CreateService() => new SqlService([new ClickHouseEngine()]);

        private static Database CreateDatabase(string databaseName, string? password = null) => new()
        {
            Server = new Server
            {
                Engine = DatabaseEngine.ClickHouse,
                HostName = Host,
                Port = Port,
                DefaultUserName = UserName,
                DefaultPassword = Password
            },
            DatabaseName = databaseName,
            Username = null,
            Password = password
        };

        private static async Task<DataResult> RunAsync(string script, string databaseName = "DbAnalytics_One")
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
            DataResult dataResult = await RunAsync("SELECT count() AS c FROM Products; SELECT * FROM Products WHERE Id = 0; SELECT 'x;y' AS s");

            Assert.Null(dataResult.ErrorMessage);
            Assert.Equal(3, dataResult.Tables.Count);
            Assert.Equal(3UL, Convert.ToUInt64(dataResult.Tables[0].Rows[0]["c"]));
            Assert.Empty(dataResult.Tables[1].Rows);
            Assert.Equal("x;y", dataResult.Tables[2].Rows[0]["s"]);
        }

        [Fact]
        public async Task ExecuteSqlAsync_Insert_ReportsWrittenRows()
        {
            string table = $"qs_test_{Guid.NewGuid():N}";

            DataResult dataResult = await RunAsync(
                $"CREATE TABLE {table} (a UInt8) ENGINE = Memory; INSERT INTO {table} VALUES (1), (2); DROP TABLE {table}");

            Assert.Null(dataResult.ErrorMessage);
            Assert.Empty(dataResult.Tables);
            Assert.Equal(2, dataResult.RecordsAffected);
        }

        [Fact]
        public async Task ExecuteSqlAsync_CompositeAndWideTypes_AreConvertedToText()
        {
            DataResult dataResult = await RunAsync(
                "SELECT [1, 2] AS arr, (1, 'a') AS tup, map('k', 1) AS m, toUInt256(1) AS big, toIPv4('1.2.3.4') AS ip, toUUID('00000000-0000-0000-0000-000000000001') AS id");

            Assert.Null(dataResult.ErrorMessage);
            Dictionary<string, object?> row = Assert.Single(Assert.Single(dataResult.Tables).Rows);
            Assert.Equal("[1,2]", row["arr"]);
            Assert.Equal("[1,\"a\"]", row["tup"]);
            Assert.Equal("{\"k\":1}", row["m"]);
            Assert.Equal("1", row["big"]);
            Assert.Equal("1.2.3.4", row["ip"]);
            Assert.Equal(Guid.Parse("00000000-0000-0000-0000-000000000001"), row["id"]);
        }

        [Fact]
        public async Task ExecuteSqlAsync_FailingStatement_ReportsItsNumberAndNoTables()
        {
            DataResult dataResult = await RunAsync("SELECT 1; SELECT * FROM DoesNotExist; SELECT 3");

            Assert.NotNull(dataResult.ErrorMessage);
            Assert.StartsWith("Statement 2:", dataResult.ErrorMessage);
            Assert.Contains("DoesNotExist", dataResult.ErrorMessage);
            Assert.Empty(dataResult.Tables);
        }

        [Fact]
        public async Task ExecuteSqlAsync_WrongPassword_ReturnsErrorInsteadOfThrowing()
        {
            DataResult[] dataResults = await CreateService().ExecuteSqlAsync(
                "SELECT 1", [CreateDatabase("DbAnalytics_One", "wrong-password")], CancellationToken.None);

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
                [CreateDatabase("DbAnalytics_One"), CreateDatabase("DbAnalytics_Two")], CancellationToken.None);

            Assert.Equal(2, received.Count);
            Assert.Equal(["DbAnalytics_One", "DbAnalytics_Two"],
                dataResults.Select(r => (string)r.Tables[0].Rows[0]["DatabaseName"]!).Order().ToArray());
        }

        [Fact]
        public async Task ExecuteSqlAsync_Cancelled_ThrowsAndKillsTheQueryOnTheServer()
        {
            string marker = $"qs_cancel_{Guid.NewGuid():N}";
            using CancellationTokenSource cancellationTokenSource = new(TimeSpan.FromMilliseconds(1500));

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => CreateService().ExecuteSqlAsync(
                $"SELECT sleepEachRow(1), '{marker}' FROM numbers(30) SETTINGS max_block_size = 1",
                [CreateDatabase("DbAnalytics_One")], cancellationTokenSource.Token));

            // KILL QUERY ... ASYNC: give the server a few seconds to stop it.
            Stopwatch stopwatch = Stopwatch.StartNew();
            ulong running;
            do
            {
                await Task.Delay(250, TestContext.Current.CancellationToken);
                DataResult check = await RunAsync(
                    $"SELECT count() AS c FROM system.processes WHERE query LIKE '%{marker}%' AND query NOT LIKE '%system.processes%'");
                running = Convert.ToUInt64(check.Tables[0].Rows[0]["c"]);
            }
            while (running > 0 && stopwatch.Elapsed < TimeSpan.FromSeconds(10));

            Assert.Equal(0UL, running);
        }

        // ---------------------------------------------------------------- ListDatabasesAsync

        [Fact]
        public async Task ListDatabasesAsync_ListsTheUserDatabasesWithoutTheSystemOnes()
        {
            DatabaseListResult result = await CreateService().ListDatabasesAsync(CreateDatabase("default").Server, null, CancellationToken.None);

            Assert.Null(result.ErrorMessage);
            Assert.Contains("DbAnalytics_One", result.Databases);
            Assert.Contains("DbAnalytics_Two", result.Databases);
            foreach (string systemDatabase in new[] { "system", "INFORMATION_SCHEMA", "information_schema" })
            {
                Assert.DoesNotContain(systemDatabase, result.Databases, StringComparer.OrdinalIgnoreCase);
            }
            Assert.Equal(result.Databases.Order(StringComparer.OrdinalIgnoreCase), result.Databases);
        }

        [Fact]
        public async Task ListDatabasesAsync_ReportsAConnectionErrorInsteadOfThrowing()
        {
            Server server = CreateDatabase("default").Server;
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
