using SqlThunderstorm.Domain.Entities;
using SqlThunderstorm.Web.Localization;
using System.ComponentModel.DataAnnotations;

namespace SqlThunderstorm.Web.Models.Settings
{
    public sealed record ServerForm
    {
        [EnumDataType(typeof(DatabaseEngine), ErrorMessage = Translations.Keys.Settings.Validation.EngineUnknown)]
        public required DatabaseEngine Engine { get; init; }

        [Required(ErrorMessage = Translations.Keys.Settings.Validation.HostRequired)]
        [StringLength(253, ErrorMessage = Translations.Keys.Settings.Validation.HostLength)]
        [DisplayFormat(ConvertEmptyStringToNull = false)] // "" stays "" (rejected by [Required]): never null
        public required string HostName { get; init; }

        [Range(1, 65535, ErrorMessage = Translations.Keys.Settings.Validation.PortRange)]
        public required int Port { get; init; }

        [StringLength(128, ErrorMessage = Translations.Keys.Settings.Validation.UserNameLength)]
        public required string? DefaultUserName { get; init; }

        /// <summary>New password typed by the user; empty means "keep the current one".</summary>
        [StringLength(256, ErrorMessage = Translations.Keys.Settings.Validation.PasswordLength)]
        public required string? DefaultPassword { get; init; }

        /// <summary>Encrypted current password, round-tripped by the form (never plain text).</summary>
        [StringLength(4096)]
        public required string? DefaultPasswordToken { get; init; }

        public required bool ClearDefaultPassword { get; init; }

        /// <summary>
        /// Oracle only: service whose schemas "Browse" lists (an Oracle connection needs one). Not saved: the page
        /// prefills it with the service of the server's first database.
        /// </summary>
        [StringLength(128, ErrorMessage = Translations.Keys.Settings.Validation.ServiceLength)]
        public required string? ServiceName { get; init; }

        [Required(ErrorMessage = Translations.Keys.Settings.Validation.DatabaseRequired)]
        [MinLength(1, ErrorMessage = Translations.Keys.Settings.Validation.DatabaseRequired)]
        public required IReadOnlyList<DatabaseForm> Databases { get; init; }
    }
}
