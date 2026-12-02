namespace SqlThunderstorm.Domain.Entities
{
    public class Database
    {
        public required Server Server { get; init; }

        public required string DatabaseName { get; init; }

        public required string? Username { get; init; }

        public required string? Password { get; init; }
    }
}
