using SqlThunderstorm.Web.Localization;
using System.ComponentModel.DataAnnotations;

namespace SqlThunderstorm.Web.Models.Account
{
    /// <summary>Login form of <c>/Account/Login</c>.</summary>
    public sealed record LoginForm
    {
        [Required(ErrorMessage = Translations.Keys.Account.Validation.UserNameRequired)]
        [StringLength(128, ErrorMessage = Translations.Keys.Account.Validation.UserNameLength)]
        public required string Username { get; init; }

        [Required(ErrorMessage = Translations.Keys.Account.Validation.PasswordRequired)]
        [StringLength(256, ErrorMessage = Translations.Keys.Account.Validation.PasswordLength)]
        public required string Password { get; init; }

        /// <summary>Local URL to go back to after the login (only local URLs are followed).</summary>
        [StringLength(2048)]
        public required string? ReturnUrl { get; init; }
    }
}
