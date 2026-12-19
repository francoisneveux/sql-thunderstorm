namespace SqlThunderstorm.Web.Models.History
{
    /// <summary>One click on Execute: every script run against the selected group and environments.</summary>
    public sealed record ExecutionRecord
    {
        public required string Id { get; init; }

        public required DateTimeOffset StartedAt { get; init; }

        public required string Group { get; init; }

        public required IReadOnlyList<string> Environments { get; init; }

        /// <summary>Name of the signed-in account that clicked Execute (or called the API); null while the application is public. Not required: executions stored before lack it.</summary>
        public string? ExecutedBy { get; init; }

        public required IReadOnlyList<ExecutedScript> Scripts { get; init; }
    }
}
