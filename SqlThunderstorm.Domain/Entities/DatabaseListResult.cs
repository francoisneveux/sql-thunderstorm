namespace SqlThunderstorm.Domain.Entities
{
    /// <summary>
    /// The databases found on a server (<see cref="Services.ISqlEngine.ListDatabasesAsync"/>), system databases
    /// excluded, sorted by name; or why they could not be listed.
    /// </summary>
    public class DatabaseListResult
    {
        /// <summary>Names as they must be configured (Oracle: <c>SERVICE/SCHEMA</c>); empty on error.</summary>
        public required IReadOnlyList<string> Databases { get; init; }

        /// <summary>Connection or SQL error; null on success.</summary>
        public required string? ErrorMessage { get; init; }

        public static DatabaseListResult Success(IReadOnlyList<string> databases)
        {
            return new DatabaseListResult { Databases = databases, ErrorMessage = null };
        }

        public static DatabaseListResult Failure(string errorMessage)
        {
            return new DatabaseListResult { Databases = [], ErrorMessage = errorMessage };
        }
    }
}
