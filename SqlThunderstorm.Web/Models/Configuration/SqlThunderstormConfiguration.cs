using SqlThunderstorm.Domain.Entities;

namespace SqlThunderstorm.Web.Models.Configuration
{
    public class SqlThunderstormConfiguration
    {
        /// <summary>Groups of environments (a group = one type of database, e.g. "Billing").</summary>
        public GroupConfiguration[] Groups { get; set; } = Array.Empty<GroupConfiguration>();

        /// <summary>
        /// Legacy flat list (before groups existed). Only read: on load it is moved into a
        /// "Default" group, and it is never written back.
        /// </summary>
        public EnvironmentConfiguration[]? Environments { get; set; }
    }

    public class GroupConfiguration
    {
        public required string Name { get; set; }
        public EnvironmentConfiguration[] Environments { get; set; } = Array.Empty<EnvironmentConfiguration>();
    }

    public class EnvironmentConfiguration
    {
        public required string Name { get; set; }
        public ServerConfiguration[] Servers { get; set; } = Array.Empty<ServerConfiguration>();
    }

    public class ServerConfiguration
    {
        /// <summary>Database engine (DBMS) of the server; absent in older files = SQL Server.</summary>
        public DatabaseEngine Engine { get; set; } = DatabaseEngine.SqlServer;
        public required string HostName { get; set; }
        public required int Port { get; set; }
        public string? DefaultUserName { get; set; }
        public string? DefaultPassword { get; set; }
        public DatabaseConfiguration[] Databases { get; set; } = Array.Empty<DatabaseConfiguration>();
    }

    public class DatabaseConfiguration
    {
        public required string Name { get; set; }
        public string? Username { get; set; }
        public string? Password { get; set; }
    }
}
