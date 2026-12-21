using SqlThunderstorm.Domain.Entities;

namespace SqlThunderstorm.Web.Models.Configuration
{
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
}
