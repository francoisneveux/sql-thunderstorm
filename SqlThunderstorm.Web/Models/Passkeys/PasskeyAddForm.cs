using SqlThunderstorm.Web.Localization;
using SqlThunderstorm.Web.Models.Account;
using System.ComponentModel.DataAnnotations;

namespace SqlThunderstorm.Web.Models.Passkeys
{
    /// <summary>A passkey registered on the Passkeys page: the credential created by the authenticator and its name.</summary>
    public sealed record PasskeyAddForm
    {
        /// <summary>JSON of the <c>PublicKeyCredential</c> returned by <c>navigator.credentials.create()</c>.</summary>
        [Required(ErrorMessage = Translations.Keys.Passkeys.Validation.CredentialRequired)]
        [StringLength(PasskeyLimits.CredentialJsonLength, ErrorMessage = Translations.Keys.Passkeys.Validation.CredentialRequired)]
        public required string CredentialJson { get; init; }

        /// <summary>Name shown in the list (e.g. "Work laptop"); empty = a default name.</summary>
        [StringLength(PasskeyLimits.NameLength, ErrorMessage = Translations.Keys.Passkeys.Validation.NameLength)]
        public required string? Name { get; init; }
    }
}
