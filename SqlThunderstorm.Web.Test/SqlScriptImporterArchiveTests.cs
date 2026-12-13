using Microsoft.AspNetCore.Http;
using SqlThunderstorm.Web.Models.ScriptImport;
using SqlThunderstorm.Web.Services;
using System.IO.Compression;
using System.Net;
using System.Text;

namespace SqlThunderstorm.Web.Test
{
    /// <summary>
    /// Import of .zip and .7z archives (fixtures made with 7-Zip: <c>scripts.zip</c>/<c>scripts.7z</c> hold root.sql,
    /// migrations/001.sql, migrations/002.sql and readme.txt, the zip also __MACOSX/root.sql; the 7z is solid LZMA2;
    /// the encrypted ones hold root.sql, password "Secret").
    /// </summary>
    public class SqlScriptImporterArchiveTests
    {
        [Theory]
        [InlineData("scripts.zip")]
        [InlineData("scripts.7z")]
        public async Task FromFiles_Archive_ImportsEverySqlEntrySortedAndNamedAfterItsFolder(string fixture)
        {
            ScriptImportResult result = await ImportFixtureAsync(fixture, rootOnly: false);

            Assert.Equal(["migrations_001.sql", "migrations_002.sql", "root.sql"], result.Scripts.Select(s => s.Name));
            Assert.Equal("CREATE TABLE a (id int);\n", result.Scripts[0].Content);
            Assert.Equal("SELECT 1;\n", result.Scripts[2].Content);
            Assert.Empty(result.Skipped);
        }

        [Theory]
        [InlineData("scripts.zip")]
        [InlineData("scripts.7z")]
        public async Task FromFiles_ArchiveRootOnly_KeepsOnlyRootScripts(string fixture)
        {
            ScriptImportResult result = await ImportFixtureAsync(fixture, rootOnly: true);

            ImportedScript script = Assert.Single(result.Scripts);
            Assert.Equal("root.sql", script.Name);
        }

        [Theory]
        [InlineData("encrypted.zip")]
        [InlineData("encrypted.7z")]
        [InlineData("encrypted-headers.7z")]
        public async Task FromFiles_EncryptedArchive_IsRefused(string fixture)
        {
            ScriptImportException exception = await Assert.ThrowsAsync<ScriptImportException>(() => ImportFixtureAsync(fixture, rootOnly: false));

            Assert.Equal($"{fixture} is password-protected (not supported)", exception.Message);
        }

        [Theory]
        [InlineData("scripts.zip", "broken.zip", "is not a valid zip file")]
        [InlineData("scripts.7z", "broken.7z", "is not a valid 7z file")]
        public async Task FromFiles_TruncatedArchive_IsReportedAsInvalid(string fixture, string fileName, string expected)
        {
            byte[] bytes = await File.ReadAllBytesAsync(FixturePath(fixture), TestContext.Current.CancellationToken);
            byte[] truncated = bytes[..(bytes.Length / 2)];

            ScriptImportException exception = await Assert.ThrowsAsync<ScriptImportException>(() => ImportBytesAsync(fileName, truncated, rootOnly: false));

            Assert.StartsWith($"{fileName} {expected}", exception.Message);
        }

        [Fact]
        public async Task FromFiles_DeflatedZip_IsImported()
        {
            string script = string.Concat(Enumerable.Repeat("SELECT * FROM products WHERE id = 1;\n", 200));
            using MemoryStream zip = new();
            using (ZipArchive archive = new(zip, ZipArchiveMode.Create, leaveOpen: true))
            {
                ZipArchiveEntry entry = archive.CreateEntry("big.sql", CompressionLevel.Optimal);
                await using Stream stream = await entry.OpenAsync(TestContext.Current.CancellationToken);
                await stream.WriteAsync(Encoding.UTF8.GetBytes(script), TestContext.Current.CancellationToken);
            }

            ScriptImportResult result = await ImportBytesAsync("deflated.zip", zip.ToArray(), rootOnly: false);

            Assert.Equal(script, Assert.Single(result.Scripts).Content);
        }

        [Theory]
        [InlineData("scripts.zip")]
        [InlineData("scripts.7z")]
        public async Task FromUrl_ArchiveWithoutExtension_IsDetectedBySignature(string fixture)
        {
            byte[] bytes = await File.ReadAllBytesAsync(FixturePath(fixture), TestContext.Current.CancellationToken);
            SqlScriptImporter importer = new(new StubHttpClientFactory(bytes), TestTranslations.English);

            ScriptImportResult result = await importer.FromUrlAsync("https://example.test/download?id=42", rootOnly: false, CancellationToken.None);

            Assert.Equal(3, result.Scripts.Count);
        }

        private static async Task<ScriptImportResult> ImportFixtureAsync(string fixture, bool rootOnly)
        {
            byte[] bytes = await File.ReadAllBytesAsync(FixturePath(fixture));
            return await ImportBytesAsync(fixture, bytes, rootOnly);
        }

        private static async Task<ScriptImportResult> ImportBytesAsync(string fileName, byte[] bytes, bool rootOnly)
        {
            SqlScriptImporter importer = new(new StubHttpClientFactory([]), TestTranslations.English);
            using MemoryStream stream = new(bytes);
            FormFile file = new(stream, 0, bytes.Length, "files", fileName);
            return await importer.FromFilesAsync([file], rootOnly, CancellationToken.None);
        }

        private static string FixturePath(string fixture)
        {
            return Path.Combine(AppContext.BaseDirectory, "Fixtures", fixture);
        }

        private sealed class StubHttpClientFactory(byte[] body) : IHttpClientFactory
        {
            public HttpClient CreateClient(string name)
            {
                return new HttpClient(new StubHandler(body));
            }
        }

        private sealed class StubHandler(byte[] body) : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                HttpResponseMessage response = new(HttpStatusCode.OK) { Content = new ByteArrayContent(body), RequestMessage = request };
                return Task.FromResult(response);
            }
        }
    }
}
