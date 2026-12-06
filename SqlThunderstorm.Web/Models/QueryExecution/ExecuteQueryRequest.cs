using SqlThunderstorm.Web.Localization;
using System.ComponentModel.DataAnnotations;

namespace SqlThunderstorm.Web.Models.QueryExecution
{
    public class ExecuteQueryRequest
    {
        [Required(ErrorMessage = Translations.Keys.Home.Validation.GroupSelected)]
        [StringLength(100, MinimumLength = 1, ErrorMessage = Translations.Keys.Home.Validation.GroupNameRange)]
        public required string Group { get; init; }

        [Required(ErrorMessage = Translations.Keys.Home.Validation.EnvironmentSelected)]
        [MinLength(1, ErrorMessage = Translations.Keys.Home.Validation.EnvironmentSelected)]
        public required IReadOnlyList<string> Environments { get; init; }

        [Required(ErrorMessage = Translations.Keys.Home.Validation.QueryRequired)]
        [StringLength(100000, MinimumLength = 1, ErrorMessage = Translations.Keys.Home.Validation.QueryLength)]
        public required string Query { get; init; }
    }
}
