namespace SqlThunderstorm.Web.Models.ScriptImport
{
    /// <summary>Scripts extracted by an import, in order, and the files that were ignored.</summary>
    public class ScriptImportResult
    {
        public required IReadOnlyList<ImportedScript> Scripts { get; init; }

        /// <summary>Selected local files that are not .sql, .zip or .7z.</summary>
        public required IReadOnlyList<string> Skipped { get; init; }
    }
}
