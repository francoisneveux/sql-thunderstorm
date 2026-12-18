namespace SqlThunderstorm.Web.Models.Configuration
{
    /// <summary>
    /// One login account as stored in the configuration file (Settings &gt; Users). Read and written by
    /// <c>JsonUserStore</c>, the store of ASP.NET Core Identity's UserManager (working copy: <see cref="SqlThunderstorm.Web.Models.Account.AppUser"/>).
    /// </summary>
    public class UserConfiguration
    {
        /// <summary>Stable identifier (Identity's user id), kept in the login cookie: renaming keeps the session.</summary>
        public required string Id { get; init; }

        public required string Username { get; init; }

        /// <summary>Hash of Identity's PasswordHasher (salted PBKDF2, versioned): the password itself is never stored.</summary>
        public required string PasswordHash { get; init; }

        /// <summary>Identity's security stamp, renewed when the password changes: a session opened before is signed out.</summary>
        public required string SecurityStamp { get; init; }

        /// <summary>
        /// Identity's concurrency stamp, renewed on every save: a write from a copy read before another save is refused
        /// (e.g. a failed sign-in finishing after an admin reset the password cannot restore the old hash).
        /// </summary>
        public required string ConcurrencyStamp { get; init; }

        public required AuthRole Role { get; init; }

        /// <summary>Failed sign-ins in a row (Identity lockout).</summary>
        public required int AccessFailedCount { get; init; }

        /// <summary>End of the lockout after too many failed sign-ins; null = not locked.</summary>
        public required DateTimeOffset? LockoutEnd { get; init; }

        /// <summary>Passkeys the user registered on their own devices (page Passkeys); empty = password only.</summary>
        public required IReadOnlyList<PasskeyConfiguration> Passkeys { get; init; }
    }
}
