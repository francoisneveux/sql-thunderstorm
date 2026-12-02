namespace SqlThunderstorm.Web.Models.History
{
    public class ExecutionDetailViewModel
    {
        public required ExecutionRecord Execution { get; init; }

        public required TimeSpan Retention { get; init; }

        public required long SizeBytes { get; init; }

        public required TimeZoneInfo TimeZone { get; init; }

        public required DateTimeOffset Now { get; init; }
    }
}
