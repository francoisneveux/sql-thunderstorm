using SqlThunderstorm.Web.Models.Configuration;
using SqlThunderstorm.Web.Localization;
using System.ComponentModel.DataAnnotations;

namespace SqlThunderstorm.Web.Models.Users
{
    /// <summary>One account edited in Settings &gt; Users. The password is never sent back to the browser.</summary>
    public sealed record UserEditForm
    {
        /// <summary>Name of the account as currently stored; null for a new account.</summary>
        [StringLength(128)]
        public required string? OriginalName { get; init; }

        [Required(ErrorMessage = Translations.Keys.Users.Validation.NameRequired)]
        [StringLength(128, ErrorMessage = Translations.Keys.Users.Validation.NameLength)]
        [DisplayFormat(ConvertEmptyStringToNull = false)] // "" stays "" (rejected by [Required]): never null
        public required string Name { get; init; }

        [EnumDataType(typeof(AuthRole), ErrorMessage = Translations.Keys.Users.Validation.RoleUnknown)]
        public required AuthRole Role { get; init; }

        /// <summary>
        /// New password; empty = unchanged (required for a new account). The policy (length, distinct characters) is
        /// ASP.NET Core Identity's PasswordValidator, checked by the UserManager; here only the size of the input.
        /// </summary>
        [StringLength(256, ErrorMessage = Translations.Keys.Users.Validation.PasswordLength)]
        public required string? Password { get; init; }

        /// <summary>The same password typed again, so a typing mistake is not saved; empty when <see cref="Password"/> is.</summary>
        [Compare(nameof(Password), ErrorMessage = Translations.Keys.Users.Validation.PasswordMismatch)]
        public required string? PasswordConfirmation { get; init; }
    }
}
