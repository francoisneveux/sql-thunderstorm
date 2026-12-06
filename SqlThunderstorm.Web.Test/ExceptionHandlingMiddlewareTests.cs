using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using SqlThunderstorm.Web.Middleware;
using SqlThunderstorm.Web.Services;
using System.Text.Json;

namespace SqlThunderstorm.Web.Test
{
    /// <summary><see cref="ExceptionHandlingMiddleware"/>: how a request exception becomes a response.</summary>
    public class ExceptionHandlingMiddlewareTests
    {
        [Fact]
        public async Task ScriptImportException_IsA400WithItsMessage()
        {
            DefaultHttpContext context = NewContext("/api/scriptimport/url");

            await Run(context, new ScriptImportException("The download timed out"));

            Assert.Equal(StatusCodes.Status400BadRequest, context.Response.StatusCode);
            Assert.Equal("application/problem+json", context.Response.ContentType);
            JsonElement problem = ReadBody(context);
            Assert.Equal("The download timed out", problem.GetProperty("detail").GetString());
            Assert.Equal(400, problem.GetProperty("status").GetInt32());
        }

        [Fact]
        public async Task UnexpectedExceptionOnApi_IsA500WithoutTheExceptionMessage()
        {
            DefaultHttpContext context = NewContext("/api/environments");

            await Run(context, new InvalidOperationException("Server=db01;Password=secret"));

            Assert.Equal(StatusCodes.Status500InternalServerError, context.Response.StatusCode);
            JsonElement problem = ReadBody(context);
            string detail = problem.GetProperty("detail").GetString() ?? string.Empty;
            Assert.StartsWith("An unexpected error occurred", detail);
            Assert.DoesNotContain("secret", detail);
            Assert.True(problem.TryGetProperty("traceId", out _));
        }

        [Fact]
        public async Task UnexpectedExceptionOnPage_RedirectsToTheErrorPage()
        {
            DefaultHttpContext context = NewContext("/Settings");
            context.Request.PathBase = "/sqlthunderstorm";

            await Run(context, new InvalidOperationException("boom"));

            Assert.Equal(StatusCodes.Status302Found, context.Response.StatusCode);
            Assert.Equal("/sqlthunderstorm/Home/Error", context.Response.Headers.Location.ToString());
        }

        [Fact]
        public async Task CancellationOfAnAbortedRequest_IsNotAnError()
        {
            DefaultHttpContext context = NewContext("/api/scriptimport/url");
            using CancellationTokenSource aborted = new();
            await aborted.CancelAsync();
            context.RequestAborted = aborted.Token;

            await Run(context, new OperationCanceledException(aborted.Token));

            Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
            Assert.Equal(0, context.Response.Body.Length);
        }

        [Fact]
        public async Task CancellationOfALiveRequest_IsA500()
        {
            DefaultHttpContext context = NewContext("/api/queryexecution/execute");

            await Run(context, new TaskCanceledException("HttpClient timeout"));

            Assert.Equal(StatusCodes.Status500InternalServerError, context.Response.StatusCode);
        }

        [Fact]
        public async Task NoException_LeavesTheResponseAlone()
        {
            DefaultHttpContext context = NewContext("/api/environments");
            ExceptionHandlingMiddleware middleware = new(ctx =>
            {
                ctx.Response.StatusCode = StatusCodes.Status204NoContent;
                return Task.CompletedTask;
            }, NullLogger<ExceptionHandlingMiddleware>.Instance);

            await middleware.InvokeAsync(context);

            Assert.Equal(StatusCodes.Status204NoContent, context.Response.StatusCode);
        }

        private static DefaultHttpContext NewContext(string path)
        {
            DefaultHttpContext context = new();
            context.Request.Method = HttpMethods.Post;
            context.Request.Path = path;
            context.Response.Body = new MemoryStream();
            return context;
        }

        private static Task Run(HttpContext context, Exception exception)
        {
            ExceptionHandlingMiddleware middleware = new(_ => throw exception, NullLogger<ExceptionHandlingMiddleware>.Instance);
            return middleware.InvokeAsync(context);
        }

        private static JsonElement ReadBody(HttpContext context)
        {
            context.Response.Body.Position = 0;
            return JsonDocument.Parse(context.Response.Body).RootElement;
        }
    }
}
