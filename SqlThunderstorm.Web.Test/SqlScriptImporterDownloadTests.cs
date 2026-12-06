using SqlThunderstorm.Web.Services;

namespace SqlThunderstorm.Web.Test
{
    /// <summary>
    /// <see cref="SqlScriptImporter.FromUrlAsync"/>: download failures become a <see cref="ScriptImportException"/>
    /// (a 400 for the user), the cancellation of the request stays a cancellation.
    /// </summary>
    public class SqlScriptImporterDownloadTests
    {
        [Fact]
        public async Task NetworkFailure_IsAnImportError()
        {
            SqlScriptImporter importer = Importer(new HttpRequestException("No such host is known."));

            ScriptImportException exception = await Assert.ThrowsAsync<ScriptImportException>(() => Import(importer, CancellationToken.None));

            Assert.Equal("Unable to download the file: No such host is known.", exception.Message);
            Assert.IsType<HttpRequestException>(exception.InnerException);
        }

        [Fact]
        public async Task RefusedAddress_IsAnImportErrorWithTheRefusalMessage()
        {
            HttpRequestException wrapped = new("connect failed", new SqlScriptImporter.BlockedHostException("169.254.169.254"));
            SqlScriptImporter importer = Importer(wrapped);

            ScriptImportException exception = await Assert.ThrowsAsync<ScriptImportException>(() => Import(importer, CancellationToken.None));

            Assert.Equal("Unable to download the file: 169.254.169.254 cannot be reached from SQL Thunderstorm", exception.Message);
        }

        [Fact]
        public async Task ClientTimeout_IsAnImportError()
        {
            SqlScriptImporter importer = Importer(new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout"));

            ScriptImportException exception = await Assert.ThrowsAsync<ScriptImportException>(() => Import(importer, CancellationToken.None));

            Assert.Equal("The download timed out", exception.Message);
        }

        [Fact]
        public async Task CancelledRequest_StaysCancelled()
        {
            using CancellationTokenSource cancellation = new();
            cancellation.Cancel();
            SqlScriptImporter importer = Importer(new TaskCanceledException("cancelled", null, cancellation.Token));

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Import(importer, cancellation.Token));
        }

        private static Task Import(SqlScriptImporter importer, CancellationToken cancellationToken)
        {
            return importer.FromUrlAsync("https://example.test/script.sql", rootOnly: false, cancellationToken);
        }

        private static SqlScriptImporter Importer(Exception failure)
        {
            return new SqlScriptImporter(new FailingHttpClientFactory(failure), TestTranslations.English);
        }

        private sealed class FailingHttpClientFactory(Exception failure) : IHttpClientFactory
        {
            public HttpClient CreateClient(string name)
            {
                return new HttpClient(new FailingHandler(failure));
            }
        }

        private sealed class FailingHandler(Exception failure) : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                return Task.FromException<HttpResponseMessage>(failure);
            }
        }
    }
}
