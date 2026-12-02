using SqlThunderstorm.Web.Models.QueryExecution;

namespace SqlThunderstorm.Web.Models.History
{
    /// <summary>One script (one SQL file) of an execution, with the result of every target database.</summary>
    public sealed record ExecutedScript
    {
        public required string Source { get; init; }

        public required string Query { get; init; }

        public required DateTimeOffset ExecutedAt { get; init; }

        public required long DurationMs { get; init; }

        public required ExecutionStatus Status { get; init; }

        public required string? Error { get; init; }

        public required IReadOnlyList<QueryResult> Results { get; init; }
    }
}
