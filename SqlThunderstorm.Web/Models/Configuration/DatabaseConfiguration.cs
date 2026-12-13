namespace SqlThunderstorm.Web.Models.Configuration
{
    public class DatabaseConfiguration
    {
        public required string Name { get; init; }
        public required string? Username { get; init; }
        public required string? Password { get; init; }
    }
}
