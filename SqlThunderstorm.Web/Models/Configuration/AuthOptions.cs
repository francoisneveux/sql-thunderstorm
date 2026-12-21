namespace SqlThunderstorm.Web.Models.Configuration
{
    /// <summary>
    /// Bound from <c>SqlThunderstorm:Auth</c>. The accounts themselves are not configuration: they are edited in
    /// Settings &gt; Users and stored hashed in the configuration file (none = the application is public).
    /// </summary>
    public class AuthOptions
    {
        public const string SectionName = "SqlThunderstorm:Auth";

        /// <summary>How long a login lasts without activity (sliding), in hours.</summary>
        public int SessionHours { get; set; } = 12;
    }
}
