using SqlThunderstorm.Domain.Entities;

namespace SqlThunderstorm.Domain.Services
{
    /// <summary>
    /// Executes a script on one database of a given engine (DBMS). One implementation per engine,
    /// each in its own <c>SqlThunderstorm.Infrastructure.*</c> project; <see cref="SqlService"/> routes
    /// every database to the engine of its server.
    /// </summary>
    public interface ISqlEngine
    {
        DatabaseEngine Engine { get; }

        /// <summary>
        /// Runs the script and returns every result set. A connection or SQL error must be reported
        /// in <see cref="DataResult.ErrorMessage"/> instead of being thrown, so the other databases
        /// keep executing; only cancellation may throw.
        /// </summary>
        Task<DataResult> ExecuteAsync(string script, Database database, CancellationToken cancellationToken);

        /// <summary>
        /// Lists the user databases of a server with its default credentials (system databases excluded), sorted
        /// by name, as they must be configured. A connection or SQL error is reported in
        /// <see cref="DatabaseListResult.ErrorMessage"/> instead of being thrown; only cancellation may throw.
        /// </summary>
        /// <param name="server">Server to list, connected to with its default user name and password.</param>
        /// <param name="serviceName">
        /// Oracle only (required there): the service to connect to; the schemas found are returned as
        /// <c>SERVICE/SCHEMA</c>. The other engines ignore it.
        /// </param>
        /// <param name="cancellationToken">Stops the listing (thrown as cancellation, not reported as an error).</param>
        Task<DatabaseListResult> ListDatabasesAsync(Server server, string? serviceName, CancellationToken cancellationToken);
    }
}
