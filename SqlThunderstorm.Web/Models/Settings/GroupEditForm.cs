using SqlThunderstorm.Web.Localization;
using System.ComponentModel.DataAnnotations;

namespace SqlThunderstorm.Web.Models.Settings
{
    public sealed record GroupEditForm
    {
        /// <summary>Name of the group as currently stored; null for a new group.</summary>
        [StringLength(100)]
        public required string? OriginalName { get; init; }

        [Required(ErrorMessage = Translations.Keys.Settings.Validation.GroupNameRequired)]
        [StringLength(100, ErrorMessage = Translations.Keys.Settings.Validation.GroupNameLength)]
        [DisplayFormat(ConvertEmptyStringToNull = false)] // "" stays "" (rejected by [Required]): never null
        public required string Name { get; init; }
    }
}
