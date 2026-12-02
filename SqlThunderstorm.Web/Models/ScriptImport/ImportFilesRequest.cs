using System.ComponentModel.DataAnnotations;

namespace SqlThunderstorm.Web.Models.ScriptImport
{
    /// <summary>Import of local .sql files and/or .zip/.7z archives of .sql files (multipart form).</summary>
    public class ImportFilesRequest
    {
        [Required(ErrorMessage = "At least one file must be selected")]
        [MinLength(1, ErrorMessage = "At least one file must be selected")]
        [MaxLength(200, ErrorMessage = "At most 200 files can be imported at once")]
        public required IReadOnlyList<IFormFile> Files { get; init; }

        /// <summary>For a zip/7z: keep only the .sql files at the root of the archive.</summary>
        public required bool RootOnly { get; init; }
    }
}
