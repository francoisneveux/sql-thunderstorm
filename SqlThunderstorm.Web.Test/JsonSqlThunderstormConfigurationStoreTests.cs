using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using SqlThunderstorm.Domain.Entities;
using SqlThunderstorm.Web.Models.Configuration;
using SqlThunderstorm.Web.Services;

namespace SqlThunderstorm.Web.Test
{
    /// <summary>
    /// <see cref="JsonSqlThunderstormConfigurationStore"/>: the file holds every property and is read strictly (an
    /// incomplete file is refused), the seed comes from the configuration section, passwords are encrypted.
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
        public void Current_FileWithoutNullValues_ReadsThemAsNull()
        {
            File.WriteAllText(Path.Combine(_directory, "config.json"), """
                { "Groups": [ { "Name": "Billing", "Environments": [ { "Name": "Dev", "Servers": [
                    { "Engine": "SqlServer", "HostName": "sql01", "Port": 1433, "Databases": [ { "Name": "app" } ] } ] } ] } ],
                  "Users": [] }
                """);

            using JsonSqlThunderstormConfigurationStore store = CreateStore([]);

            ServerConfiguration server = store.Current.Groups[0].Environments[0].Servers[0];
            Assert.Null(server.DefaultUserName);
            Assert.Null(server.DefaultPassword);
            DatabaseConfiguration database = Assert.Single(server.Databases);
            Assert.Null(database.Username);
            Assert.Null(database.Password);
        }

        [Fact]
        public async Task Current_FileWrittenBeforeTheAccounts_HasNoUser()
        {
            string path = Path.Combine(_directory, "config.json");
            File.WriteAllText(path, """
                { "Groups": [ { "Name": "Billing", "Environments": [ { "Name": "Dev", "Servers": [
                    { "Engine": "SqlServer", "HostName": "sql01", "Port": 1433, "Databases": [ { "Name": "app" } ] } ] } ] } ] }
                """);

            using JsonSqlThunderstormConfigurationStore store = CreateStore([]);

            Assert.Equal("Billing", Assert.Single(store.Current.Groups).Name);
            Assert.Empty(store.Current.Users);
            // The next save writes the list
            await store.UpdateAsync(c => new SqlThunderstormConfiguration { Groups = c.Groups, Users = c.Users }, TestContext.Current.CancellationToken);
            Assert.Contains("\"Users\": []", File.ReadAllText(path));
        }

        [Theory]
        // A property that cannot be null left out (here the server's Engine)
        [InlineData("""{ "Groups": [ { "Name": "Billing", "Environments": [ { "Name": "Dev", "Servers": [ { "HostName": "sql01", "Port": 1433, "Databases": [] } ] } ] } ], "Users": [] }""")]
        // A list left out, or null
        [InlineData("""{ "Users": [] }""")]
        [InlineData("""{ "Groups": null, "Users": [] }""")]
        [InlineData("""{ "Groups": [], "Users": null }""")]
        [InlineData("null")]
        public void Current_IncompleteFile_IsRefused(string json)
        {
            File.WriteAllText(Path.Combine(_directory, "config.json"), json);

            using JsonSqlThunderstormConfigurationStore store = CreateStore([]);

            InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => store.Current);
            Assert.Contains("config.json", error.Message);
        }

        [Fact]
        public void Current_SeedFromSettings_WritesTheFile()
        {
            using JsonSqlThunderstormConfigurationStore store = CreateStore(new Dictionary<string, string?>
            {
                ["SqlThunderstorm:Groups:0:Name"] = "Test",
                ["SqlThunderstorm:Groups:0:Environments:0:Name"] = "Dev",
                ["SqlThunderstorm:Groups:0:Environments:0:Servers:0:HostName"] = "sql01",
                ["SqlThunderstorm:Groups:0:Environments:0:Servers:0:Port"] = "1433",
                ["SqlThunderstorm:Groups:0:Environments:0:Servers:0:DefaultPassword"] = "secret",
                ["SqlThunderstorm:Groups:0:Environments:0:Servers:0:Databases:0:Name"] = "app"
            });

            ServerConfiguration server = Assert.Single(Assert.Single(Assert.Single(store.Current.Groups).Environments).Servers);
            Assert.Equal(DatabaseEngine.SqlServer, server.Engine);
            Assert.Equal("secret", server.DefaultPassword);
            Assert.Equal("app", Assert.Single(server.Databases).Name);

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
                LockoutEnd = new DateTimeOffset(2030, 1, 2, 3, 4, 5, TimeSpan.Zero),
                Passkeys =
                [
                    new PasskeyConfiguration
                    {
                        CredentialId = "AQID",
                        PublicKey = "BAUG",
                        Name = "Laptop",
                        CreatedAt = new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.Zero),
                        SignCount = 7,
                        Transports = ["internal", "hybrid"],
                        IsUserVerified = true,
                        IsBackupEligible = true,
                        IsBackedUp = true,
                        AttestationObject = "Bw",
                        ClientDataJson = "CA"
                    }
                ]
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
            PasskeyConfiguration passkey = Assert.Single(read.Passkeys);
            Assert.Equal("AQID", passkey.CredentialId);
            Assert.Equal("BAUG", passkey.PublicKey);
            Assert.Equal("Laptop", passkey.Name);
            Assert.Equal(7u, passkey.SignCount);
            Assert.Equal(["internal", "hybrid"], passkey.Transports);
            Assert.True(passkey.IsBackedUp);
            string json = await File.ReadAllTextAsync(Path.Combine(_directory, "config.json"), TestContext.Current.CancellationToken);
            Assert.Contains("\"PasswordHash\": \"AQAAAAIAAYagAAAAEhash\"", json);
            Assert.Contains("\"Role\": \"User\"", json);
        }

    }
}
