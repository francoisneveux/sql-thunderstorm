using SqlThunderstorm.Domain.Entities;
using SqlThunderstorm.Domain.Services;
using SqlThunderstorm.Infrastructure.SQLServer.Service;
using System.Collections.Concurrent;

namespace SqlThunderstorm.Infrastructure.SQLServer.Test
{
    /// <summary>
    /// Integration tests for <see cref="SqlService"/> with <see cref="SqlServerEngine"/>. They require 3 SQL Server instances
    /// (the dev docker-compose creates them) with DbTest_* databases created by
    /// docker/sqlserver/init.sh. Server addresses are read from TEST_SQLSERVER_HOST_/PORT_1..3
    /// so the tests run both on the host (localhost:14330-14332) and inside the test-runner
    /// container (sqlserver-test-1..3:1433).
    /// </summary>
    public class SqlServerServiceTests
    {
        private const string SaUserName = "sa";
        private static readonly string SaPassword = Environment.GetEnvironmentVariable("SA_PASSWORD") ?? "P@ssword?2026-1234";

        private static readonly (string Host, int Port)[] TestServers =
        [
            (Environment.GetEnvironmentVariable("TEST_SQLSERVER_HOST_1") ?? "localhost",
                int.TryParse(Environment.GetEnvironmentVariable("TEST_SQLSERVER_PORT_1"), out int port1) ? port1 : 14330),
            (Environment.GetEnvironmentVariable("TEST_SQLSERVER_HOST_2") ?? "localhost",
                int.TryParse(Environment.GetEnvironmentVariable("TEST_SQLSERVER_PORT_2"), out int port2) ? port2 : 14331),
            (Environment.GetEnvironmentVariable("TEST_SQLSERVER_HOST_3") ?? "localhost",
                int.TryParse(Environment.GetEnvironmentVariable("TEST_SQLSERVER_PORT_3"), out int port3) ? port3 : 14332)
        ];

        private static Database CreateDatabase(string databaseName, int serverIndex = 0) => new()
        {
            Server = new Server
            {
                Engine = DatabaseEngine.SqlServer,
                HostName = TestServers[serverIndex].Host,
                Port = TestServers[serverIndex].Port,
                DefaultUserName = SaUserName,
                DefaultPassword = SaPassword
            },
            DatabaseName = databaseName,
            Username = null,
            Password = null
        };

        [Fact]
        public async Task ExecuteSqlAsync_ReportsAnErrorWhenNoEngineIsRegistered()
        {
            //Arrange
            SqlService sqlService = new SqlService([]);
            Database database = CreateDatabase("DbTest_One");
            ConcurrentBag<DataResult> received = [];
            sqlService.OnResultReceived += (_, e) => received.Add(e.DataResult);

            //Act
            DataResult[] dataResults = await sqlService.ExecuteSqlAsync("SELECT 1", [database], CancellationToken.None);

            //Assert
            DataResult dataResult = Assert.Single(dataResults);
            Assert.Equal("No engine is registered for SqlServer", dataResult.ErrorMessage);
            Assert.Empty(dataResult.Tables);
            Assert.Single(received);
        }

        [Fact]
        public async Task ExecuteSqlAsync_SelectsRowsFromProductsTable()
        {
            //Arrange
            SqlService sqlService = new SqlService([new SqlServerEngine()]);
            Database database = CreateDatabase("DbTest_One");

            //Act
            DataResult[] dataResults = await sqlService.ExecuteSqlAsync("SELECT * FROM dbo.Products", [database], CancellationToken.None);

            //Assert
            DataResult dataResult = Assert.Single(dataResults);
            Assert.Equal("DbTest_One", dataResult.Database.DatabaseName);
            Assert.Single(dataResult.Tables);
            ResultTable table = dataResult.Tables[0];
            Assert.Equal(3, table.Rows.Count);
            Assert.Contains(table.Columns, column => column == "Id");
            Assert.Contains(table.Columns, column => column == "Name");
            Assert.Contains(table.Columns, column => column == "Price");
            Assert.Contains(table.Columns, column => column == "Stock");
        }

        [Fact]
        public async Task ExecuteSqlAsync_AcrossMultipleDatabases_ReturnsOneResultPerDatabase()
        {
            //Arrange
            SqlService sqlService = new SqlService([new SqlServerEngine()]);
            Database[] databases =
            [
                CreateDatabase("DbTest_One"),
                CreateDatabase("DbTest_Two"),
                CreateDatabase("DbTest_Three")
            ];

            //Act
            DataResult[] dataResults = await sqlService.ExecuteSqlAsync("SELECT COUNT(*) AS ProductCount FROM dbo.Products", databases, CancellationToken.None);

            //Assert
            Assert.Equal(3, dataResults.Length);
            Assert.All(dataResults, dataResult => Assert.Single(dataResult.Tables));
            Assert.All(dataResults, dataResult => Assert.Equal(3, Convert.ToInt32(dataResult.Tables[0].Rows[0]["ProductCount"])));
            Assert.Equal(databases.Select(database => database.DatabaseName), dataResults.Select(dataResult => dataResult.Database.DatabaseName));
        }

        [Fact]
        public async Task ExecuteSqlAsync_MultipleStatements_CreatesOneTablePerResultSet()
        {
            //Arrange
            SqlService sqlService = new SqlService([new SqlServerEngine()]);
            Database database = CreateDatabase("DbTest_One");
            string script = "SELECT * FROM dbo.Products\r\nSELECT ServerName FROM dbo.ServerInfo";

            //Act
            DataResult[] dataResults = await sqlService.ExecuteSqlAsync(script, [database], CancellationToken.None);

            //Assert
            DataResult dataResult = Assert.Single(dataResults);
            Assert.Equal(2, dataResult.Tables.Count);
            Assert.Equal(3, dataResult.Tables[0].Rows.Count);
            Assert.Single(dataResult.Tables[1].Rows);
        }

        [Fact]
        public async Task ExecuteSqlAsync_RaisesOnResultReceivedEventPerDatabase()
        {
            //Arrange
            SqlService sqlService = new SqlService([new SqlServerEngine()]);
            ConcurrentBag<DataResult> receivedResults = new();
            sqlService.OnResultReceived += (_, e) => receivedResults.Add(e.DataResult);
            Database[] databases =
            [
                CreateDatabase("DbTest_One"),
                CreateDatabase("DbTest_Two")
            ];

            //Act
            DataResult[] dataResults = await sqlService.ExecuteSqlAsync("SELECT TOP 1 * FROM dbo.Products", databases, CancellationToken.None);

            //Assert
            Assert.Equal(2, dataResults.Length);
            Assert.Equal(2, receivedResults.Count);
            Assert.Equal(
                databases.Select(database => database.DatabaseName).OrderBy(name => name, StringComparer.Ordinal),
                receivedResults.Select(dataResult => dataResult.Database.DatabaseName).OrderBy(name => name, StringComparer.Ordinal));
        }

        [Fact]
        public async Task ExecuteSqlAsync_AcrossMultipleServers_ReturnsOneResultPerServer()
        {
            //Arrange
            SqlService sqlService = new SqlService([new SqlServerEngine()]);
            Database[] databases =
            [
                CreateDatabase("DbTest_One", 0),
                CreateDatabase("DbTest_Four", 1),
                CreateDatabase("DbTest_Seven", 2)
            ];

            //Act
            DataResult[] dataResults = await sqlService.ExecuteSqlAsync("SELECT TOP 1 Name FROM dbo.Products", databases, CancellationToken.None);

            //Assert
            Assert.Equal(3, dataResults.Length);
            Assert.Equal(new[] { "DbTest_One", "DbTest_Four", "DbTest_Seven" }, dataResults.Select(dataResult => dataResult.Database.DatabaseName).ToArray());
        }

        [Fact]
        public async Task ExecuteSqlAsync_DatabaseLevelCredentials_OverrideServerDefaults()
        {
            //Arrange
            SqlService sqlService = new SqlService([new SqlServerEngine()]);
            Server server = new()
            {
                Engine = DatabaseEngine.SqlServer,
                HostName = TestServers[0].Host,
                Port = TestServers[0].Port,
                DefaultUserName = SaUserName,
                DefaultPassword = "WrongPassword!"
            };
            Database database = new()
            {
                Server = server,
                DatabaseName = "DbTest_One",
                Username = SaUserName,
                Password = SaPassword
            };

            //Act
            DataResult[] dataResults = await sqlService.ExecuteSqlAsync("SELECT COUNT(*) AS ProductCount FROM dbo.Products", [database], CancellationToken.None);

            //Assert
            DataResult dataResult = Assert.Single(dataResults);
            Assert.Single(dataResult.Tables);
            Assert.Equal(3, Convert.ToInt32(dataResult.Tables[0].Rows[0]["ProductCount"]));
        }

        [Fact]
        public async Task ExecuteSqlAsync_WithDelayedScript_MeasuresDuration()
        {
            //Arrange
            SqlService sqlService = new SqlService([new SqlServerEngine()]);
            Database database = CreateDatabase("DbTest_One");

            //Act
            DataResult[] dataResults = await sqlService.ExecuteSqlAsync("WAITFOR DELAY '00:00:00.300'; SELECT 1 AS Value", [database], CancellationToken.None);

            //Assert
            // WAITFOR is timed by SQL Server's own scheduler clock, which can end the delay a few ms
            // before the client Stopwatch sees 300 ms (299.35 ms observed on CI): allow a tolerance.
            DataResult dataResult = Assert.Single(dataResults);
            Assert.True(dataResult.Duration >= TimeSpan.FromMilliseconds(250), $"Expected about 300 ms, got {dataResult.Duration.TotalMilliseconds} ms");
        }

        [Fact]
        public async Task ExecuteSqlAsync_WithCancelledToken_ThrowsOperationCanceledException()
        {
            //Arrange
            SqlService sqlService = new SqlService([new SqlServerEngine()]);
            Database database = CreateDatabase("DbTest_One");
            using CancellationTokenSource cancellationTokenSource = new();
            cancellationTokenSource.Cancel();

            //Act & Assert
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                sqlService.ExecuteSqlAsync("SELECT * FROM dbo.Products", [database], cancellationTokenSource.Token));
        }

        [Fact]
        public async Task ExecuteSqlAsync_WithInvalidScript_ReturnsErrorMessage()
        {
            //Arrange
            SqlService sqlService = new SqlService([new SqlServerEngine()]);
            Database database = CreateDatabase("DbTest_One");

            //Act
            DataResult[] dataResults = await sqlService.ExecuteSqlAsync("SELECT * FROM dbo.DoesNotExist", [database], CancellationToken.None);

            //Assert
            DataResult dataResult = Assert.Single(dataResults);
            Assert.Contains("DoesNotExist", dataResult.ErrorMessage);
            Assert.Empty(dataResult.Tables);
        }

        [Fact]
        public async Task ExecuteSqlAsync_WhenOneDatabaseFails_OtherDatabasesStillReturnResults()
        {
            //Arrange
            SqlService sqlService = new SqlService([new SqlServerEngine()]);
            Database[] databases = [CreateDatabase("DbTest_One", 0), CreateDatabase("DbTest_DoesNotExist", 1), CreateDatabase("DbTest_Seven", 2)];
            ConcurrentBag<DataResult> received = [];
            sqlService.OnResultReceived += (_, args) => received.Add(args.DataResult);

            //Act
            DataResult[] dataResults = await sqlService.ExecuteSqlAsync("SELECT COUNT(*) AS ProductCount FROM dbo.Products", databases, CancellationToken.None);

            //Assert
            Assert.Equal(3, dataResults.Length);
            Assert.Equal(3, received.Count);
            DataResult failed = Assert.Single(dataResults, r => r.ErrorMessage is not null);
            Assert.Equal("DbTest_DoesNotExist", failed.Database.DatabaseName);
            Assert.All(dataResults.Where(r => r.ErrorMessage is null), r => Assert.Single(r.Tables));
        }

        // ---------------------------------------------------------------- ListDatabasesAsync

        [Fact]
        public async Task ListDatabasesAsync_ListsTheUserDatabasesWithoutTheSystemOnes()
        {
            DatabaseListResult result = await new SqlService([new SqlServerEngine()]).ListDatabasesAsync(CreateDatabase("master").Server, null, CancellationToken.None);

            Assert.Null(result.ErrorMessage);
            Assert.Contains("DbTest_One", result.Databases);
            foreach (string systemDatabase in new[] { "master", "tempdb", "model", "msdb" })
            {
                Assert.DoesNotContain(systemDatabase, result.Databases, StringComparer.OrdinalIgnoreCase);
            }
            Assert.Equal(result.Databases.Order(StringComparer.OrdinalIgnoreCase), result.Databases);
        }

        [Fact]
        public async Task ListDatabasesAsync_ReportsAConnectionErrorInsteadOfThrowing()
        {
            Server server = CreateDatabase("master").Server;
            Server wrongPassword = new Server
            {
                Engine = server.Engine,
                HostName = server.HostName,
                Port = server.Port,
                DefaultUserName = server.DefaultUserName,
                DefaultPassword = "wrong-password"
            };

            DatabaseListResult result = await new SqlService([new SqlServerEngine()]).ListDatabasesAsync(wrongPassword, null, CancellationToken.None);

            Assert.NotNull(result.ErrorMessage);
            Assert.Empty(result.Databases);
        }

        [Fact]
        public async Task ListDatabasesAsync_ReportsAnErrorWhenNoEngineIsRegistered()
        {
            DatabaseListResult result = await new SqlService([]).ListDatabasesAsync(CreateDatabase("master").Server, null, CancellationToken.None);

            Assert.Equal("No engine is registered for SqlServer", result.ErrorMessage);
            Assert.Empty(result.Databases);
        }

    }
}
