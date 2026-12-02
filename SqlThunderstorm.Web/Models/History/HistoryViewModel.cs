namespace SqlThunderstorm.Web.Models.History
{
    public class HistoryViewModel
    {
        public required IReadOnlyList<ExecutionSummary> Executions { get; init; }

        public required int TotalCount { get; init; }

        public required string? Filter { get; init; }

        public required TimeSpan Retention { get; init; }

        /// <summary>Result of the last purge (shown once), or null.</summary>
        public required string? Message { get; init; }

        /// <summary>Disk space used by all the stored executions.</summary>
        public required long TotalSizeBytes { get; init; }

        public required TimeZoneInfo TimeZone { get; init; }

        public required DateTimeOffset Now { get; init; }

        /// <summary>Execution shown in the main pane (also loaded alone by AJAX), or null.</summary>
        public required ExecutionDetailViewModel? Detail { get; init; }
    }
}
