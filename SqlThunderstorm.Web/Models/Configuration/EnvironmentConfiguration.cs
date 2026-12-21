namespace SqlThunderstorm.Web.Models.Configuration
{
    public class EnvironmentConfiguration
    {
        public required string Name { get; init; }
        public required ServerConfiguration[] Servers { get; init; }
    }
}
