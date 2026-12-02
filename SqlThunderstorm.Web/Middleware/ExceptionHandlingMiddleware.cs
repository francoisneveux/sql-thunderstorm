using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using SqlThunderstorm.Web.Services;

namespace SqlThunderstorm.Web.Middleware
{
    /// <summary>
    /// The one place where request exceptions are turned into responses (controllers never catch):
    /// <list type="bullet">
    /// <item><see cref="ScriptImportException"/> → 400, its message shown to the user (logged as a warning)</item>
    /// <item>cancellation of an aborted request (client gone) → nothing to answer, not an error</item>
    /// <item>anything else → 500, logged as an error: ProblemDetails for <c>/api</c>, <c>/hubs</c> and
    /// <c>[ApiController]</c> endpoints (without the exception message, which may hold server details),
    /// a redirection to the error page for MVC pages</item>
    /// </list>
    /// An exception thrown once the response has started cannot be answered and is rethrown.
    /// </summary>
    public sealed class ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger)
    {
        public const string ErrorPath = "/Home/Error";

        public async Task InvokeAsync(HttpContext context)
        {
            try
            {
                await next(context);
            }
            catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
            {
                logger.LogDebug("Request {Method} {Path} aborted by the client", context.Request.Method, context.Request.Path);
            }
            catch (Exception exception) when (!context.Response.HasStarted)
            {
                await HandleAsync(context, exception);
            }
        }

        private async Task HandleAsync(HttpContext context, Exception exception)
        {
            string traceId = Activity.Current?.Id ?? context.TraceIdentifier;

            if (exception is ScriptImportException)
            {
                logger.LogWarning(exception, "{Method} {Path} refused: {Reason}", context.Request.Method, context.Request.Path, exception.Message);
                await WriteProblemAsync(context, StatusCodes.Status400BadRequest, "Import failed", exception.Message, traceId);
            }
            else
            {
                logger.LogError(exception, "Unhandled exception on {Method} {Path} (trace {TraceId})", context.Request.Method, context.Request.Path, traceId);
                if (IsApiRequest(context))
                {
                    await WriteProblemAsync(context, StatusCodes.Status500InternalServerError, "Internal Server Error",
                        $"An unexpected error occurred (trace id {traceId})", traceId);
                }
                else
                {
                    context.Response.Clear();
                    context.Response.Redirect($"{context.Request.PathBase}{ErrorPath}");
                }
            }
        }

        private static bool IsApiRequest(HttpContext context)
        {
            return context.GetEndpoint()?.Metadata.GetMetadata<ApiControllerAttribute>() is not null
                || context.Request.Path.StartsWithSegments("/api")
                || context.Request.Path.StartsWithSegments("/hubs");
        }

        private static async Task WriteProblemAsync(HttpContext context, int status, string title, string detail, string traceId)
        {
            ProblemDetails problem = new()
            {
                Status = status,
                Title = title,
                Detail = detail,
                Extensions = { ["traceId"] = traceId }
            };

            context.Response.Clear();
            context.Response.StatusCode = status;
            await context.Response.WriteAsJsonAsync(problem, options: null, contentType: "application/problem+json", context.RequestAborted);
        }
    }
}
