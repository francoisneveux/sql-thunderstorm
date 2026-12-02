namespace SqlThunderstorm.Web.Services
{
    /// <summary>Deletes expired executions at startup, then every <see cref="Interval"/>.</summary>
    public sealed class HistoryPurgeService(
        IExecutionHistoryStore historyStore,
        ILogger<HistoryPurgeService> logger) : BackgroundService
    {
        private static readonly TimeSpan Interval = TimeSpan.FromMinutes(15);

        private readonly IExecutionHistoryStore _historyStore = historyStore;
        private readonly ILogger<HistoryPurgeService> _logger = logger;

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            using PeriodicTimer timer = new(Interval);

            do
            {
                try
                {
                    int deleted = await _historyStore.PurgeExpiredAsync(stoppingToken);
                    if (deleted > 0)
                    {
                        _logger.LogInformation("{Count} expired execution(s) purged from history", deleted);
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogError(ex, "Error purging execution history");
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
    }
}
