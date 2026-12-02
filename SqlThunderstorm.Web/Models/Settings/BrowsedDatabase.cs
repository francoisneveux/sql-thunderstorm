namespace SqlThunderstorm.Web.Models.Settings
{
    /// <summary>A database found on a server by "Browse".</summary>
    public sealed record BrowsedDatabase
    {
        public required string Name { get; init; }

        /// <summary>Already listed on this server in the form: shown checked and disabled.</summary>
        public required bool IsConfigured { get; init; }
    }
}
