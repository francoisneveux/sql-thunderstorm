using SqlThunderstorm.Domain.Entities;

namespace SqlThunderstorm.Web.Models.Configuration
{
    // Immutable (required init, no default value): built in code, bound from the "SqlThunderstorm" section by
    // the reflection ConfigurationBinder (seed) and read from the JSON file by JsonSqlThunderstormConfigurationStore,
    // which turns what the file or the section leaves out into an empty list / null / SqlServer.

    public class SqlThunderstormConfiguration
    {
        /// <summary>Groups of environments (a group = one type of database, e.g. "Billing").</summary>
        public required GroupConfiguration[] Groups { get; init; }
    }

    public class GroupConfiguration
    {
        public required string Name { get; init; }
        public required EnvironmentConfiguration[] Environments { get; init; }
    }

    public class EnvironmentConfiguration
    {
        public required string Name { get; init; }
        public required ServerConfiguration[] Servers { get; init; }
    }

    public class ServerConfiguration
    {
        /// <summary>Database engine (DBMS) of the server; absent in a file or the settings = SQL Server.</summary>
        public required DatabaseEngine Engine { get; init; }
        public required string HostName { get; init; }
        public required int Port { get; init; }
        public required string? DefaultUserName { get; init; }
        public required string? DefaultPassword { get; init; }
        public required DatabaseConfiguration[] Databases { get; init; }
    }

    public class DatabaseConfiguration
    {
        public required string Name { get; init; }
        public required string? Username { get; init; }
        public required string? Password { get; init; }
    }
}
