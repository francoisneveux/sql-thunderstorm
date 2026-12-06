using SqlThunderstorm.Web.Localization;
using System.ComponentModel.DataAnnotations;

namespace SqlThunderstorm.Web.Models.Settings
{
    public sealed record EnvironmentForm
    {
        [Required(ErrorMessage = Translations.Keys.Settings.Validation.EnvironmentNameRequired)]
        [StringLength(100, ErrorMessage = Translations.Keys.Settings.Validation.EnvironmentNameLength)]
        [DisplayFormat(ConvertEmptyStringToNull = false)] // "" stays "" (rejected by [Required]): never null
        public required string Name { get; init; }

        [Required(ErrorMessage = Translations.Keys.Settings.Validation.ServerRequired)]
        [MinLength(1, ErrorMessage = Translations.Keys.Settings.Validation.ServerRequired)]
        public required IReadOnlyList<ServerForm> Servers { get; init; }
    }
}
