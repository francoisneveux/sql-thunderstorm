namespace SqlThunderstorm.Web.Models.History
{
    /// <summary>Lightweight view of an <see cref="ExecutionRecord"/> kept in memory for the history list.</summary>
    public sealed record ExecutionSummary
    {
        public required string Id { get; init; }

        public required DateTimeOffset StartedAt { get; init; }

        public required string Group { get; init; }

        public required IReadOnlyList<string> Environments { get; init; }

        public required IReadOnlyList<string> Sources { get; init; }

        public required int TargetCount { get; init; }

        public required int ErrorCount { get; init; }

        public required ExecutionStatus Status { get; init; }

        /// <summary>Size of the execution file on disk.</summary>
        public required long SizeBytes { get; init; }

        /// <summary>Group, environments, sources and query texts, used by the sidebar filter.</summary>
        public required string SearchText { get; init; }
    }
}
