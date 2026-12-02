namespace SqlThunderstorm.Domain.Entities
{
    public class ResultTable
    {
        public required IReadOnlyList<string> Columns { get; init; }

        public required IReadOnlyList<Dictionary<string, object?>> Rows { get; init; }
    }
}
