using SqlThunderstorm.Web.Models.Configuration;

namespace SqlThunderstorm.Web.Services
{
    /// <summary>
    /// Owns the editable SQL Thunderstorm configuration (environments, servers, databases).
    /// The configuration lives in a JSON file outside the application binaries so it
    /// survives restarts and redeployments; passwords are encrypted at rest.
    /// </summary>
    public interface ISqlThunderstormConfigurationStore
    {
        /// <summary>Absolute path of the persisted configuration file.</summary>
        string FilePath { get; }

        /// <summary>Current configuration, with passwords decrypted.</summary>
        SqlThunderstormConfiguration Current { get; }

        /// <summary>
        /// Applies <paramref name="update"/> to the current configuration, persists the result and makes
        /// it the current one. Updates are serialized, so concurrent edits of different environments
        /// don't overwrite each other.
        /// </summary>
        Task UpdateAsync(Func<SqlThunderstormConfiguration, SqlThunderstormConfiguration> update, CancellationToken cancellationToken);
    }
}
