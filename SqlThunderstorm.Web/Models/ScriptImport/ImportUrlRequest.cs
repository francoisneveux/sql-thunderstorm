using SqlThunderstorm.Web.Localization;
using System.ComponentModel.DataAnnotations;

namespace SqlThunderstorm.Web.Models.ScriptImport
{
    /// <summary>Import of a .sql file or a .zip/.7z of .sql files downloaded by the server from a URL.</summary>
    public class ImportUrlRequest
    {
        [Required(ErrorMessage = Translations.Keys.Home.Validation.UrlRequired)]
        [StringLength(2048, MinimumLength = 1, ErrorMessage = Translations.Keys.Home.Validation.UrlLength)]
        [Url(ErrorMessage = Translations.Keys.Home.Validation.UrlInvalid)]
        public required string Url { get; init; }

        /// <summary>For a zip/7z: keep only the .sql files at the root of the archive.</summary>
        public required bool RootOnly { get; init; }
    }
}
