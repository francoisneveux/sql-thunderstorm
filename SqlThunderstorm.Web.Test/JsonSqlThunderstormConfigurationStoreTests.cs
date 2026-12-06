using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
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
        }

        private sealed class TestHostEnvironment(string contentRootPath) : IHostEnvironment
        {
            public string EnvironmentName { get; set; } = Environments.Development;
            public string ApplicationName { get; set; } = "SqlThunderstorm.Web.Test";
            public string ContentRootPath { get; set; } = contentRootPath;
            public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
        }
    }
}
