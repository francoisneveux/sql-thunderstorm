using SqlThunderstorm.Web.Localization;
using System.ComponentModel.DataAnnotations;

namespace SqlThunderstorm.Web.Models.Settings
{
    public sealed record DatabaseForm
    {
        [Required(ErrorMessage = Translations.Keys.Settings.Validation.DatabaseNameRequired)]
        [StringLength(128, ErrorMessage = Translations.Keys.Settings.Validation.DatabaseNameLength)]
        [DisplayFormat(ConvertEmptyStringToNull = false)] // "" stays "" (rejected by [Required]): never null
        public required string Name { get; init; }

        [StringLength(128, ErrorMessage = Translations.Keys.Settings.Validation.UserNameLength)]
        public required string? Username { get; init; }

        /// <summary>New password typed by the user; empty means "keep the current one".</summary>
        [StringLength(256, ErrorMessage = Translations.Keys.Settings.Validation.PasswordLength)]
        public required string? Password { get; init; }

        /// <summary>Encrypted current password, round-tripped by the form (never plain text).</summary>
        [StringLength(4096)]
        public required string? PasswordToken { get; init; }

        public required bool ClearPassword { get; init; }
    }
}
