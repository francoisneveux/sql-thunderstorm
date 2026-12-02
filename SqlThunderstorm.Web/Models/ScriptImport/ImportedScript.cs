namespace SqlThunderstorm.Web.Models.ScriptImport
{
    /// <summary>One SQL script to add to the editor (stored in the browser's localStorage).</summary>
    public class ImportedScript
    {
        public required string Name { get; init; }

        public required string Content { get; init; }
    }
}
