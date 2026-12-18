namespace SqlThunderstorm.Web.Models.Passkeys
{
    /// <summary>One passkey of an account, as listed on the Passkeys page and in Settings &gt; Users.</summary>
    public sealed record PasskeySummary
    {
        /// <summary>Credential id (Base64Url), posted back to delete it.</summary>
        public required string Id { get; init; }

        /// <summary>Name given when adding it; null = unnamed.</summary>
        public required string? Name { get; init; }

        /// <summary>Creation date, formatted in the browser's time zone.</summary>
        public required string CreatedAt { get; init; }

        /// <summary>Synced by its provider (password manager, iCloud Keychain, Google...): usable on the user's other devices.</summary>
        public required bool IsSynced { get; init; }
    }
}
