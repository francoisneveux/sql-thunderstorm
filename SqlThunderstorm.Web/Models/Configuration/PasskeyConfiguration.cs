namespace SqlThunderstorm.Web.Models.Configuration
{
    /// <summary>
    /// One passkey (WebAuthn credential) of an account, as stored in the configuration file: the public key and what
    /// ASP.NET Core Identity's <c>UserPasskeyInfo</c> holds. Binary values are Base64Url text. Never a secret: the
    /// private key stays in the authenticator.
    /// </summary>
    public class PasskeyConfiguration
    {
        /// <summary>Credential id given by the authenticator (Base64Url), unique across all accounts.</summary>
        public required string CredentialId { get; init; }

        /// <summary>Public key (COSE, Base64Url) checking the signature of each sign-in.</summary>
        public required string PublicKey { get; init; }

        /// <summary>Name given by the user when adding it (e.g. "Work laptop"); null = unnamed.</summary>
        public required string? Name { get; init; }

        public required DateTimeOffset CreatedAt { get; init; }

        /// <summary>Signature counter of the authenticator (0 for synced passkeys): a lower value reveals a cloned key.</summary>
        public required uint SignCount { get; init; }

        /// <summary>How the browser reaches the authenticator (internal, hybrid, usb...), offered back at sign-in; null = not reported.</summary>
        public required IReadOnlyList<string>? Transports { get; init; }

        public required bool IsUserVerified { get; init; }

        public required bool IsBackupEligible { get; init; }

        public required bool IsBackedUp { get; init; }

        /// <summary>Attestation object of the registration (Base64Url), kept as Identity keeps it.</summary>
        public required string AttestationObject { get; init; }

        /// <summary>Client data of the registration (Base64Url), kept as Identity keeps it.</summary>
        public required string ClientDataJson { get; init; }
    }
}
