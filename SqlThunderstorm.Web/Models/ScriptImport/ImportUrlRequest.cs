using System.ComponentModel.DataAnnotations;

namespace SqlThunderstorm.Web.Models.ScriptImport
{
    /// <summary>Import of a .sql file or a .zip/.7z of .sql files downloaded by the server from a URL.</summary>
    public class ImportUrlRequest
    {
        [Required(ErrorMessage = "URL is required")]
        [StringLength(2048, MinimumLength = 1, ErrorMessage = "URL must be between 1 and 2048 characters")]
        [Url(ErrorMessage = "URL must be an absolute http or https URL")]
        public required string Url { get; init; }

        /// <summary>For a zip/7z: keep only the .sql files at the root of the archive.</summary>
        public required bool RootOnly { get; init; }
    }
}
