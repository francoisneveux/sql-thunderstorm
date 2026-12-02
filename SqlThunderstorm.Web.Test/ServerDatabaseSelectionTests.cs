using SqlThunderstorm.Domain.Entities;
using SqlThunderstorm.Web.Models.Settings;
using SqlThunderstorm.Web.Services;

namespace SqlThunderstorm.Web.Test
{
    public class ServerDatabaseSelectionTests
    {
        private static ServerForm CreateServer(params DatabaseForm[] databases) => new()
        {
            Engine = DatabaseEngine.SqlServer,
            HostName = "sql01",
            Port = 1433,
            DefaultUserName = "sa",
            DefaultPassword = null,
            DefaultPasswordToken = null,
            ClearDefaultPassword = false,
            ServiceName = null,
            Databases = databases
        };

        private static DatabaseForm Named(string name) => ServerDatabaseSelection.NewDatabase(name);

        [Fact]
        public void Mark_FlagsTheDatabasesAlreadyListedIgnoringCaseAndSpaces()
        {
            ServerForm server = CreateServer(Named(" dbtest_one "), Named(""));

            IReadOnlyList<BrowsedDatabase> marked = ServerDatabaseSelection.Mark(server, ["DbTest_One", "DbTest_Two"]);

            Assert.Equal(
                [new BrowsedDatabase { Name = "DbTest_One", IsConfigured = true }, new BrowsedDatabase { Name = "DbTest_Two", IsConfigured = false }],
                marked);
        }

        [Fact]
        public void Add_AppendsOnlyTheDatabasesNotListedYet()
        {
            DatabaseForm existing = Named("DbTest_One") with { Username = "reader" };
            ServerForm server = CreateServer(existing);

            ServerForm result = ServerDatabaseSelection.Add(server, ["dbtest_one", "DbTest_Two", "DbTest_Three", "DbTest_Two", " "]);

            Assert.Equal(["DbTest_One", "DbTest_Two", "DbTest_Three"], result.Databases.Select(d => d.Name));
            Assert.Same(existing, result.Databases[0]);
            Assert.All(result.Databases.Skip(1), d => Assert.Null(d.Username));
        }

        [Fact]
        public void Add_DropsTheBlankPlaceholderOfANewServer()
        {
            DatabaseForm blankWithUser = Named("") with { Username = "reader" };
            ServerForm server = CreateServer(Named(""), blankWithUser);

            ServerForm result = ServerDatabaseSelection.Add(server, ["DbTest_One"]);

            Assert.Equal([blankWithUser, Named("DbTest_One")], result.Databases);
        }

        [Fact]
        public void Add_KeepsTheServerUnchangedWhenNothingNewIsSelected()
        {
            ServerForm server = CreateServer(Named(""), Named("DbTest_One"));

            ServerForm result = ServerDatabaseSelection.Add(server, ["DBTEST_ONE"]);

            Assert.Same(server, result);
        }

        [Fact]
        public void DefaultServiceName_PrefersTheTypedOneThenTheFirstDatabase()
        {
            ServerForm oracle = CreateServer(Named(""), Named("FREEPDB1/DBORDERS_ONE")) with { Engine = DatabaseEngine.Oracle };

            Assert.Equal("FREEPDB1", ServerDatabaseSelection.DefaultServiceName(oracle));
            Assert.Equal("ORCLPDB", ServerDatabaseSelection.DefaultServiceName(oracle with { ServiceName = " ORCLPDB " }));
            Assert.Null(ServerDatabaseSelection.DefaultServiceName(oracle with { Databases = [Named("")] }));
            Assert.Null(ServerDatabaseSelection.DefaultServiceName(oracle with { Engine = DatabaseEngine.SqlServer }));
        }
    }
}
