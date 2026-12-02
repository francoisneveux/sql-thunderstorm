using SqlThunderstorm.Domain.Entities;
using SqlThunderstorm.Domain.EventArgs;

namespace SqlThunderstorm.Domain.Services
{
    public interface ISqlService
    {
        event EventHandler<OnResultReceivedEventArgs> OnResultReceived;

        Task<DataResult[]> ExecuteSqlAsync(string script, IEnumerable<Database> databases, CancellationToken cancellationToken);

        /// <summary>Lists the databases of a server through the engine of <see cref="Server.Engine"/> (see <see cref="ISqlEngine.ListDatabasesAsync"/>).</summary>
        Task<DatabaseListResult> ListDatabasesAsync(Server server, string? serviceName, CancellationToken cancellationToken);
    }
}
