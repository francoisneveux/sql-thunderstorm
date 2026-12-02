namespace SqlThunderstorm.Web.Models.History
{
    /// <summary>One click on Execute: every script run against the selected group and environments.</summary>
    public sealed record ExecutionRecord
    {
        public required string Id { get; init; }

        public required DateTimeOffset StartedAt { get; init; }

        public required string Group { get; init; }

        public required IReadOnlyList<string> Environments { get; init; }

        public required IReadOnlyList<ExecutedScript> Scripts { get; init; }
    }
}
