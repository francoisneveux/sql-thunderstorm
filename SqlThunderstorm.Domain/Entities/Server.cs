namespace SqlThunderstorm.Domain.Entities
{
    public class Server
    {
        public required DatabaseEngine Engine { get; init; }

        public required string HostName { get; init; }

        public required int Port { get; init; }

        public required string? DefaultUserName { get; init; }

        public required string? DefaultPassword { get; init; }
    }
}
