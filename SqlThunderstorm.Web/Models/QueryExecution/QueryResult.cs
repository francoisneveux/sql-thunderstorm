using SqlThunderstorm.Domain.Entities;

namespace SqlThunderstorm.Web.Models.QueryExecution
{
    public class QueryResult
    {
        public required string Environment { get; init; }

        public required string Database { get; init; }

        public required string Server { get; init; }

        public required string? Message { get; init; }

        public required bool IsError { get; init; }

        public required string? Source { get; init; }

        public required IReadOnlyList<ResultTable> Tables { get; init; }

        public required long DurationMs { get; init; }
    }
}
