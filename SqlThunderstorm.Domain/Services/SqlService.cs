using SqlThunderstorm.Domain.Entities;
using SqlThunderstorm.Domain.EventArgs;

namespace SqlThunderstorm.Domain.Services
{
    /// <summary>
    /// Runs a script on several databases concurrently, each through the <see cref="ISqlEngine"/>
    /// of its server's engine, and raises <see cref="OnResultReceived"/> as each one finishes.
    /// </summary>
    public sealed class SqlService(IEnumerable<ISqlEngine> engines) : ISqlService
    {
        private readonly IReadOnlyDictionary<DatabaseEngine, ISqlEngine> _engines = engines.ToDictionary(engine => engine.Engine);

        public event EventHandler<OnResultReceivedEventArgs>? OnResultReceived;

        public async Task<DataResult[]> ExecuteSqlAsync(string script, IEnumerable<Database> databases,
            CancellationToken cancellationToken)
        {
            List<Task<DataResult>> tasks = [];
            foreach (Database database in databases)
            {
                tasks.Add(ExecuteSqlAsync(script, database, cancellationToken));
            }

            DataResult[] dataResults = await Task.WhenAll(tasks);

            return dataResults;
        }

        public async Task<DatabaseListResult> ListDatabasesAsync(Server server, string? serviceName, CancellationToken cancellationToken)
        {
            DatabaseListResult result = _engines.TryGetValue(server.Engine, out ISqlEngine? engine)
                ? await engine.ListDatabasesAsync(server, serviceName, cancellationToken)
                : DatabaseListResult.Failure($"No engine is registered for {server.Engine}");

            return result;
        }

        private async Task<DataResult> ExecuteSqlAsync(string script, Database database, CancellationToken cancellationToken)
        {
            DataResult dataResult;

            if (_engines.TryGetValue(database.Server.Engine, out ISqlEngine? engine))
            {
                dataResult = await engine.ExecuteAsync(script, database, cancellationToken);
            }
            else
            {
                dataResult = new DataResult
                {
                    Database = database,
                    Tables = [],
                    RecordsAffected = null,
                    Duration = TimeSpan.Zero,
                    ErrorMessage = $"No engine is registered for {database.Server.Engine}"
                };
            }

            OnResultReceived?.Invoke(this, new OnResultReceivedEventArgs { DataResult = dataResult });

            return dataResult;
        }
    }
}
