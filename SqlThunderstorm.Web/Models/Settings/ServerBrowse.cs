namespace SqlThunderstorm.Web.Models.Settings
{
    /// <summary>Result of "Browse" on one server of the edited environment: the databases found on it, or the error.</summary>
    public sealed record ServerBrowse
    {
        /// <summary>Index of the browsed server in the form.</summary>
        public required int ServerIndex { get; init; }

        public required IReadOnlyList<BrowsedDatabase> Databases { get; init; }

        /// <summary>Why the databases could not be listed; null on success.</summary>
        public required string? ErrorMessage { get; init; }
    }
}
