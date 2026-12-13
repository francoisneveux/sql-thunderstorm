using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using SqlThunderstorm.Domain.Entities;
using SqlThunderstorm.Web.Models.Configuration;
using SqlThunderstorm.Web.Services;

namespace SqlThunderstorm.Web.Test
{
    /// <summary>
    /// <see cref="JsonSqlThunderstormConfigurationStore"/> reads the required-init models from a file that omits
    /// null values and older properties, and from a configuration section that omits lists.
    /// </summary>
    public sealed class JsonSqlThunderstormConfigurationStoreTests : IDisposable
    {
        private readonly string _directory = Path.Combine(Path.GetTempPath(), $"sqlthunderstorm-tests-{Guid.NewGuid():N}");
        private readonly IDataProtectionProvider _dataProtection = new EphemeralDataProtectionProvider();

        public JsonSqlThunderstormConfigurationStoreTests()
        {
            Directory.CreateDirectory(_directory);
        }

        public void Dispose()
        {
            Directory.Delete(_directory, recursive: true);
        }

        private JsonSqlThunderstormConfigurationStore CreateStore(Dictionary<string, string?> settings)
        {
            IConfiguration configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>(settings) { ["SqlThunderstorm:ConfigPath"] = "config.json" })
                .Build();

            return new JsonSqlThunderstormConfigurationStore(
                configuration,
                new TestHostEnvironment(_directory),
                _dataProtection,
                NullLogger<JsonSqlThunderstormConfigurationStore>.Instance);
        }

        [Fact]
        public void Current_FileWithoutNullsEngineOrDatabases_IsCompleted()
        {
            File.WriteAllText(Path.Combine(_directory, "config.json"), """
                { "Groups": [ { "Name": "Billing", "Environments": [
                    { "Name": "Dev", "Servers": [
                        { "HostName": "sql01", "Port": 1433 },
                        { "Engine": "PostgreSql", "HostName": "pg01", "Port": 5432, "Databases": [ { "Name": "app" } ] } ] },
                    { "Name": "Empty" } ] } ] }
                """);

            using JsonSqlThunderstormConfigurationStore store = CreateStore([]);
            GroupConfiguration group = Assert.Single(store.Current.Groups);

            ServerConfiguration sqlServer = group.Environments[0].Servers[0];
            Assert.Equal(DatabaseEngine.SqlServer, sqlServer.Engine);
            Assert.Null(sqlServer.DefaultUserName);
            Assert.Empty(sqlServer.Databases);

            ServerConfiguration postgreSql = group.Environments[0].Servers[1];
            Assert.Equal(DatabaseEngine.PostgreSql, postgreSql.Engine);
            DatabaseConfiguration database = Assert.Single(postgreSql.Databases);
            Assert.Equal("app", database.Name);
            Assert.Null(database.Password);

            Assert.Empty(group.Environments[1].Servers);
        }

        [Fact]
        public void Current_SeedFromSettings_CompletesMissingListsAndWritesTheFile()
        {
            using JsonSqlThunderstormConfigurationStore store = CreateStore(new Dictionary<string, string?>
            {
                ["SqlThunderstorm:Groups:0:Name"] = "Test",
                ["SqlThunderstorm:Groups:0:Environments:0:Name"] = "Dev",
                ["SqlThunderstorm:Groups:0:Environments:0:Servers:0:HostName"] = "sql01",
                ["SqlThunderstorm:Groups:0:Environments:0:Servers:0:Port"] = "1433",
                ["SqlThunderstorm:Groups:0:Environments:0:Servers:0:DefaultPassword"] = "secret"
            });

            ServerConfiguration server = Assert.Single(Assert.Single(Assert.Single(store.Current.Groups).Environments).Servers);
            Assert.Equal(DatabaseEngine.SqlServer, server.Engine);
            Assert.Equal("secret", server.DefaultPassword);
            Assert.Empty(server.Databases);

            using JsonSqlThunderstormConfigurationStore reloaded = CreateStore([]);
            Assert.Equal("secret", reloaded.Current.Groups[0].Environments[0].Servers[0].DefaultPassword);
        }

        [Fact]
        public void Current_NoFileAndNoSettings_IsEmpty()
        {
            using JsonSqlThunderstormConfigurationStore store = CreateStore([]);

            Assert.Empty(store.Current.Groups);
            Assert.Empty(store.Current.Users);
        }

        [Fact]
        public void Current_FileWithoutUsers_ReadsEmptyList()
        {
            File.WriteAllText(Path.Combine(_directory, "config.json"), """{ "Groups": [] }""");

            using JsonSqlThunderstormConfigurationStore store = CreateStore([]);

            Assert.Empty(store.Current.Users);
        }

        [Fact]
        public void Current_SeedFromSettings_NeverTakesUsers()
        {
            // Accounts are only created in Settings > Users, never by configuration or environment variables
            using JsonSqlThunderstormConfigurationStore store = CreateStore(new Dictionary<string, string?>
            {
                ["SqlThunderstorm:Users:0:Username"] = "admin",
                ["SqlThunderstorm:Users:0:PasswordHash"] = "hash",
                ["SqlThunderstorm:Users:0:Role"] = "Admin"
            });

            Assert.Empty(store.Current.Users);
        }

        [Fact]
        public async Task UpdateAsync_Users_RoundTripWithTheHashVerbatim()
        {
            using JsonSqlThunderstormConfigurationStore store = CreateStore([]);
            UserConfiguration user = new()
            {
                Id = "id-1",
                Username = "alice",
                PasswordHash = "AQAAAAIAAYagAAAAEhash",
                SecurityStamp = "STAMP",
                ConcurrencyStamp = "C1",
                Role = AuthRole.User,
                AccessFailedCount = 2,
                LockoutEnd = new DateTimeOffset(2030, 1, 2, 3, 4, 5, TimeSpan.Zero)
            };

            await store.UpdateAsync(current => new SqlThunderstormConfiguration { Groups = current.Groups, Users = [user] }, CancellationToken.None);

            using JsonSqlThunderstormConfigurationStore reloaded = CreateStore([]);
            UserConfiguration read = Assert.Single(reloaded.Current.Users);
            Assert.Equal("alice", read.Username);
            Assert.Equal("AQAAAAIAAYagAAAAEhash", read.PasswordHash);
            Assert.Equal(AuthRole.User, read.Role);
            Assert.Equal("id-1", read.Id);
            Assert.Equal("STAMP", read.SecurityStamp);
            Assert.Equal("C1", read.ConcurrencyStamp);
            Assert.Equal(2, read.AccessFailedCount);
            Assert.Equal(user.LockoutEnd, read.LockoutEnd);
            string json = await File.ReadAllTextAsync(Path.Combine(_directory, "config.json"), TestContext.Current.CancellationToken);
            Assert.Contains("\"PasswordHash\": \"AQAAAAIAAYagAAAAEhash\"", json);
            Assert.Contains("\"Role\": \"User\"", json);
        }

        [Fact]
        public void Current_IncompleteAccount_IsDropped()
        {
            File.WriteAllText(Path.Combine(_directory, "config.json"), """
                { "Groups": [], "Users": [
                    { "Username": "no-id", "PasswordHash": "hash", "SecurityStamp": "S", "ConcurrencyStamp": "C", "Role": "Admin" },
                    { "Id": "2", "Username": "no-stamp", "PasswordHash": "hash", "ConcurrencyStamp": "C", "Role": "Admin" },
                    { "Id": "3", "Username": "alice", "PasswordHash": "hash", "SecurityStamp": "S", "ConcurrencyStamp": "C", "Role": "Admin" } ] }
                """);

            using JsonSqlThunderstormConfigurationStore store = CreateStore([]);

            Assert.Equal("alice", Assert.Single(store.Current.Users).Username);
        }
    }
}
