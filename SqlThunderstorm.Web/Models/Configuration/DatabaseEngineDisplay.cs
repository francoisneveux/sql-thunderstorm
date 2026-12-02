using SqlThunderstorm.Domain.Entities;

namespace SqlThunderstorm.Web.Models.Configuration
{
    /// <summary>How a <see cref="DatabaseEngine"/> is shown in the views: its label and its logo (wwwroot/img/engines).</summary>
    public static class DatabaseEngineDisplay
    {
        public static string Label(DatabaseEngine engine)
        {
            string label = engine switch
            {
                DatabaseEngine.SqlServer => "SQL Server",
                DatabaseEngine.ClickHouse => "ClickHouse",
                DatabaseEngine.PostgreSql => "PostgreSQL",
                DatabaseEngine.MySql => "MySQL",
                DatabaseEngine.Oracle => "Oracle",
                _ => engine.ToString()
            };

            return label;
        }

        /// <summary>Distinct engines of these servers, in enum order (the logos of a group or an environment).</summary>
        public static IReadOnlyList<DatabaseEngine> EnginesOf(IEnumerable<ServerConfiguration> servers)
        {
            List<DatabaseEngine> engines = servers.Select(server => server.Engine).Distinct().Order().ToList();

            return engines;
        }

        public static string IconPath(DatabaseEngine engine)
        {
            string path = $"~/img/engines/{engine.ToString().ToLowerInvariant()}.svg";

            return path;
        }
    }
}
