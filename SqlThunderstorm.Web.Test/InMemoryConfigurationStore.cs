using SqlThunderstorm.Web.Models.Configuration;
using SqlThunderstorm.Web.Services;

namespace SqlThunderstorm.Web.Test
{
    /// <summary>Configuration store kept in memory (no file), for the services that read or update it.</summary>
    public sealed class InMemoryConfigurationStore(SqlThunderstormConfiguration initial) : ISqlThunderstormConfigurationStore
    {
        public string FilePath => "memory";

        public SqlThunderstormConfiguration Current { get; private set; } = initial;

        public Task UpdateAsync(Func<SqlThunderstormConfiguration, SqlThunderstormConfiguration> update, CancellationToken cancellationToken)
        {
            Current = update(Current);

            return Task.CompletedTask;
        }
    }
}
