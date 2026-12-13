namespace SqlThunderstorm.Web.Models.Configuration
{
    // Immutable (required init, no default value): built in code, bound from the "SqlThunderstorm" section by
    // the reflection ConfigurationBinder (seed) and read from the JSON file by JsonSqlThunderstormConfigurationStore,
    // which turns what the file or the section leaves out into an empty list / null / SqlServer.

    public class SqlThunderstormConfiguration
    {
        /// <summary>Groups of environments (a group = one type of database, e.g. "Billing").</summary>
        public required GroupConfiguration[] Groups { get; init; }

        /// <summary>
        /// Accounts of the login, edited in Settings &gt; Users (never seeded from the configuration). None = the
        /// application is public; as soon as one exists, every page requires a signed-in user.
        /// </summary>
        public required UserConfiguration[] Users { get; init; }
    }
}
