using SqlThunderstorm.Web.Localization;
using System.ComponentModel.DataAnnotations;

namespace SqlThunderstorm.Web.Models.ScriptImport
{
    /// <summary>Import of local .sql files and/or .zip/.7z archives of .sql files (multipart form).</summary>
    public class ImportFilesRequest
    {
        [Required(ErrorMessage = Translations.Keys.Home.Validation.FileSelected)]
        [MinLength(1, ErrorMessage = Translations.Keys.Home.Validation.FileSelected)]
        [MaxLength(200, ErrorMessage = Translations.Keys.Home.Validation.TooManyFiles)]
        public required IReadOnlyList<IFormFile> Files { get; init; }

        /// <summary>For a zip/7z: keep only the .sql files at the root of the archive.</summary>
        public required bool RootOnly { get; init; }
    }
}
