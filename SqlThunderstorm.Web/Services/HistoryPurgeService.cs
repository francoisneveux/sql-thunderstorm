namespace SqlThunderstorm.Web.Services
{
    /// <summary>Deletes expired executions at startup, then every <see cref="Interval"/>.</summary>
    public sealed class HistoryPurgeService(
        IExecutionHistoryStore historyStore,
        ILogger<HistoryPurgeService> logger) : BackgroundService
    {
        private static readonly TimeSpan Interval = TimeSpan.FromMinutes(15);

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            using PeriodicTimer timer = new(Interval);

            do
            {
                try
                {
                    int deleted = await historyStore.PurgeExpiredAsync(stoppingToken);
                    if (deleted > 0)
                    {
                        logger.LogInformation("{Count} expired execution(s) purged from history", deleted);
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "Error purging execution history");
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
    }
}
