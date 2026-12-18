using SqlThunderstorm.Web.Localization;
using System.ComponentModel.DataAnnotations;

namespace SqlThunderstorm.Web.Models.Account
{
    /// <summary>Passkey sign-in of <c>/Account/Login</c>: the credential signed by the authenticator, posted by the page script.</summary>
    public sealed record PasskeyLoginForm
    {
        /// <summary>JSON of the <c>PublicKeyCredential</c> returned by <c>navigator.credentials.get()</c>.</summary>
        [Required(ErrorMessage = Translations.Keys.Account.Validation.PasskeyRequired)]
        [StringLength(PasskeyLimits.CredentialJsonLength, ErrorMessage = Translations.Keys.Account.Validation.PasskeyRequired)]
        public required string CredentialJson { get; init; }

        /// <summary>Local URL to go back to after the login (only local URLs are followed).</summary>
        [StringLength(2048)]
        public required string? ReturnUrl { get; init; }
    }
}
