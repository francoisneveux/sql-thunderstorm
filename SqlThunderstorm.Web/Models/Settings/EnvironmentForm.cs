using System.ComponentModel.DataAnnotations;
using SqlThunderstorm.Web.Localization;

namespace SqlThunderstorm.Web.Models.Settings
{
    public sealed record EnvironmentForm
    {
        [Required(ErrorMessage = Translations.Keys.Settings.Validation.EnvironmentNameRequired)]
        [StringLength(100, ErrorMessage = Translations.Keys.Settings.Validation.EnvironmentNameLength)]
        public required string Name { get; init; }

        [Required(ErrorMessage = Translations.Keys.Settings.Validation.ServerRequired)]
        [MinLength(1, ErrorMessage = Translations.Keys.Settings.Validation.ServerRequired)]
        public required IReadOnlyList<ServerForm> Servers { get; init; }
    }
}
