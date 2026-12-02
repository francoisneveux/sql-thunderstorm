namespace SqlThunderstorm.Web.Models.History
{
    public sealed record PurgeResult
    {
        public required int Count { get; init; }

        public required long SizeBytes { get; init; }
    }
}
