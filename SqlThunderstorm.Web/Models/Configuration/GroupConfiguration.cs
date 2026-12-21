namespace SqlThunderstorm.Web.Models.Configuration
{
    public class GroupConfiguration
    {
        public required string Name { get; init; }
        public required EnvironmentConfiguration[] Environments { get; init; }
    }
}
