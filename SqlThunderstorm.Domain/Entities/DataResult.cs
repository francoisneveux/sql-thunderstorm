namespace SqlThunderstorm.Domain.Entities
{
    public class DataResult
    {
        public required Database Database { get; init; }

        public required IReadOnlyList<ResultTable> Tables { get; init; }

        public int? RecordsAffected { get; init; }

        public required TimeSpan Duration { get; init; }

        public required string? ErrorMessage { get; init; }
    }
}
