using SqlThunderstorm.Domain.Entities;
using SqlThunderstorm.Web.Models.Configuration;

namespace SqlThunderstorm.Web.Services
{
    public class DatabaseResolver(ISqlThunderstormConfigurationStore configurationStore)
    {
        private readonly SqlThunderstormConfiguration _configuration = configurationStore.Current;

        public (List<EnvironmentConfiguration> Environments, List<(Database Database, string Environment)> Databases)?
            Resolve(string groupName, IReadOnlyList<string> environmentNames)
        {
            GroupConfiguration? group = _configuration.Groups
                .FirstOrDefault(g => string.Equals(g.Name, groupName, StringComparison.OrdinalIgnoreCase));

            List<EnvironmentConfiguration> environments = [];
            bool allFound = group is not null;
            foreach (string environmentName in environmentNames.Distinct())
            {
                EnvironmentConfiguration? environment = group?.Environments
                    .FirstOrDefault(e => e.Name == environmentName);
                if (environment is null)
                {
                    allFound = false;
                }
                else
                {
                    environments.Add(environment);
                }
            }

            List<(Database Database, string Environment)> databases = [];
            foreach (EnvironmentConfiguration environment in environments)
            {
                foreach (ServerConfiguration serverConfig in environment.Servers)
                {
                    foreach (DatabaseConfiguration dbConfig in serverConfig.Databases)
                    {
                        databases.Add((new Database
                        {
                            Server = new Server
                            {
                                Engine = serverConfig.Engine,
                                HostName = serverConfig.HostName,
                                Port = serverConfig.Port,
                                DefaultUserName = serverConfig.DefaultUserName,
                                DefaultPassword = serverConfig.DefaultPassword
                            },
                            DatabaseName = dbConfig.Name,
                            Username = dbConfig.Username,
                            Password = dbConfig.Password
                        }, environment.Name));
                    }
                }
            }

            return !allFound || databases.Count == 0
                ? null
                : (environments, databases);
        }
    }
}
