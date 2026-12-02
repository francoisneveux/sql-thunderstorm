using SqlThunderstorm.Domain.Entities;
using SqlThunderstorm.Web.Models.Settings;

namespace SqlThunderstorm.Web.Services
{
    /// <summary>
    /// The "Browse" part of the Settings page: compares the databases found on a server with those of the form and
    /// adds the ones ticked. Database names are compared trimmed and case-insensitively, like the duplicate check.
    /// </summary>
    public static class ServerDatabaseSelection
    {
        // Model binding turns an empty field into null despite the non-nullable declarations: names are tested with
        // string.IsNullOrWhiteSpace before being used.

        /// <summary>The databases found, each flagged when the server form already lists it.</summary>
        public static IReadOnlyList<BrowsedDatabase> Mark(ServerForm server, IReadOnlyList<string> found)
        {
            HashSet<string> configured = ConfiguredNames(server);

            return found
                .Select(name => new BrowsedDatabase { Name = name, IsConfigured = configured.Contains(name.Trim()) })
                .ToList();
        }

        /// <summary>
        /// Appends the selected databases the server does not list yet (server credentials). Once one is added, the
        /// blank rows (no name, no credentials: the placeholder of a new server) are dropped so the form can be saved.
        /// </summary>
        public static ServerForm Add(ServerForm server, IReadOnlyList<string> selected)
        {
            HashSet<string> names = ConfiguredNames(server);
            List<DatabaseForm> added = [];

            foreach (string name in selected.Select(n => n.Trim()).Where(n => n.Length > 0))
            {
                if (names.Add(name))
                {
                    added.Add(NewDatabase(name));
                }
            }

            ServerForm result = added.Count == 0
                ? server
                : server with { Databases = [.. server.Databases.Where(d => !IsBlank(d)), .. added] };

            return result;
        }

        /// <summary>
        /// Oracle service prefilled in the Browse field: the one typed, else the service of the server's first
        /// database (<c>SERVICE</c> or <c>SERVICE/SCHEMA</c>) if the server is an Oracle one, else none.
        /// </summary>
        public static string? DefaultServiceName(ServerForm server)
        {
            string? serviceName = !string.IsNullOrWhiteSpace(server.ServiceName)
                ? server.ServiceName.Trim()
                : server.Engine != DatabaseEngine.Oracle
                    ? null
                    : server.Databases
                        .Where(d => !string.IsNullOrWhiteSpace(d.Name))
                        .Select(d => d.Name.Split('/', 2)[0].Trim())
                        .FirstOrDefault(service => service.Length > 0);

            return serviceName;
        }

        public static DatabaseForm NewDatabase(string name)
        {
            return new DatabaseForm
            {
                Name = name,
                Username = null,
                Password = null,
                PasswordToken = null,
                ClearPassword = false
            };
        }

        private static HashSet<string> ConfiguredNames(ServerForm server)
        {
            return new HashSet<string>(
                server.Databases.Where(d => !string.IsNullOrWhiteSpace(d.Name)).Select(d => d.Name.Trim()),
                StringComparer.OrdinalIgnoreCase);
        }

        private static bool IsBlank(DatabaseForm database)
        {
            return string.IsNullOrWhiteSpace(database.Name)
                && string.IsNullOrWhiteSpace(database.Username)
                && string.IsNullOrEmpty(database.Password)
                && string.IsNullOrEmpty(database.PasswordToken);
        }
    }
}
