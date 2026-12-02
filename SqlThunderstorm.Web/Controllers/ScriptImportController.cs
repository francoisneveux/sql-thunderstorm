using Microsoft.AspNetCore.Mvc;
using SqlThunderstorm.Web.Models.ScriptImport;
using SqlThunderstorm.Web.Services;

namespace SqlThunderstorm.Web.Controllers
{
    /// <summary>
    /// Import of SQL scripts into the editor: extracts the scripts of local .sql/.zip/.7z files or of a URL and
    /// returns them; the browser stores them in localStorage (nothing is kept on the server).
    /// </summary>
    [ApiController]
    [Route("api/[controller]")]
    public class ScriptImportController(
        SqlScriptImporter importer,
        ILogger<ScriptImportController> logger) : ControllerBase
    {
        private const long MaxRequestBytes = 3 * SqlScriptImporter.MaxBytes;

        [HttpPost("files")]
        [RequestSizeLimit(MaxRequestBytes)]
        [RequestFormLimits(MultipartBodyLengthLimit = MaxRequestBytes)]
        public Task<IActionResult> ImportFiles([FromForm] ImportFilesRequest request)
        {
            return RunAsync(cancellationToken => importer.FromFilesAsync(request.Files, request.RootOnly, cancellationToken), "local files");
        }

        [HttpPost("url")]
        public Task<IActionResult> ImportUrl([FromBody] ImportUrlRequest request)
        {
            return RunAsync(cancellationToken => importer.FromUrlAsync(request.Url, request.RootOnly, cancellationToken), request.Url);
        }

        /// <summary>A failed import throws <see cref="ScriptImportException"/>, answered with a 400 by the exception middleware.</summary>
        private async Task<IActionResult> RunAsync(Func<CancellationToken, Task<ScriptImportResult>> import, string source)
        {
            ScriptImportResult imported = await import(HttpContext.RequestAborted);
            logger.LogInformation("Imported {ScriptCount} script(s) from {Source}", imported.Scripts.Count, source);
            return Ok(imported);
        }
    }
}
