using System.Net;
using I18Next.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using SqlThunderstorm.Web.Localization;
using SqlThunderstorm.Web.Models.ScriptImport;
using SharpCompress.Archives;
using SharpCompress.Archives.SevenZip;
using SharpCompress.Archives.Zip;
using SharpCompress.Common;
using SharpCompress.Readers;

namespace SqlThunderstorm.Web.Services
{
    /// <summary>
    /// Extracts SQL scripts from local files or a URL for the editor: a .sql file is one script, a .zip
    /// or .7z gives its .sql entries (all of them, or only those at the root of the archive). The scripts are
    /// returned to the browser, which stores them in localStorage: nothing is kept on the server.
    /// </summary>
    public sealed partial class SqlScriptImporter(IHttpClientFactory httpClientFactory, II18Next i18n)
    {
        /// <summary>Error messages, in the language of the current request.</summary>
        private Translations.HomeNamespace.ImportErrorsGroup Text => i18n.Home().ImportErrors;

        private static long MaxMegabytes => MaxBytes / 1024 / 1024;

        public const string HttpClientName = "script-import";

        /// <summary>Largest file (local or downloaded) and largest total of extracted scripts.</summary>
        public const long MaxBytes = 20L * 1024 * 1024;

        private const int MaxScripts = 500;

        public async Task<ScriptImportResult> FromFilesAsync(IReadOnlyList<IFormFile> files, bool rootOnly, CancellationToken cancellationToken)
        {
            ScriptCollector collector = new(rootOnly, Text);
            List<string> skipped = [];

            foreach (IFormFile file in files)
            {
                string fileName = Path.GetFileName(file.FileName);
                if (file.Length > MaxBytes)
                {
                    throw new ScriptImportException(await Text.FileTooLargeAsync(file: fileName, megabytes: MaxMegabytes));
                }

                await using Stream stream = file.OpenReadStream();
                if (fileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                {
                    using MemoryStream buffer = new();
                    await stream.CopyToAsync(buffer, cancellationToken);
                    collector.AddArchive(fileName, buffer, ArchiveFormat.Zip);
                }
                else if (fileName.EndsWith(".7z", StringComparison.OrdinalIgnoreCase))
                {
                    using MemoryStream buffer = new();
                    await stream.CopyToAsync(buffer, cancellationToken);
                    collector.AddArchive(fileName, buffer, ArchiveFormat.SevenZip);
                }
                else if (fileName.EndsWith(".sql", StringComparison.OrdinalIgnoreCase))
                {
                    collector.AddScript(fileName, await ReadTextAsync(stream, cancellationToken), file.Length);
                }
                else
                {
                    skipped.Add(fileName);
                }
            }

            return collector.ToResult(skipped);
        }

        public async Task<ScriptImportResult> FromUrlAsync(string url, bool rootOnly, CancellationToken cancellationToken)
        {
            if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out Uri? uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                throw new ScriptImportException(await Text.UrlInvalidAsync());
            }

            DownloadedFile download = await DownloadAsync(uri, cancellationToken);
            using MemoryStream buffer = download.Content;
            string fileName = download.FileName;
            ScriptCollector collector = new(rootOnly, Text);

            if (IsZip(buffer))
            {
                collector.AddArchive(fileName, buffer, ArchiveFormat.Zip);
            }
            else if (IsSevenZip(buffer))
            {
                collector.AddArchive(fileName, buffer, ArchiveFormat.SevenZip);
            }
            else if (download.MediaType is "text/html" or "application/xhtml+xml")
            {
                throw new ScriptImportException(await Text.HtmlPageAsync());
            }
            else
            {
                buffer.Position = 0;
                string scriptName = fileName.EndsWith(".sql", StringComparison.OrdinalIgnoreCase)
                    ? fileName
                    : $"{(Path.GetFileNameWithoutExtension(fileName) is { Length: > 0 } stem ? stem : "script")}.sql";
                collector.AddScript(scriptName, await ReadTextAsync(buffer, cancellationToken), buffer.Length);
            }

            return collector.ToResult([]);
        }

        /// <summary>
        /// Downloads the file (at most <see cref="MaxBytes"/>). Network failures, a refused address and the client
        /// timeout become a <see cref="ScriptImportException"/> shown to the user; a cancelled request stays cancelled.
        /// </summary>
        private async Task<DownloadedFile> DownloadAsync(Uri uri, CancellationToken cancellationToken)
        {
            MemoryStream buffer = new();
            DownloadedFile? download = null;
            try
            {
                HttpClient client = httpClientFactory.CreateClient(HttpClientName);
                using HttpResponseMessage response = await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
                if (!response.IsSuccessStatusCode)
                {
                    throw new ScriptImportException(await Text.HttpErrorAsync(status: (int)response.StatusCode, reason: response.ReasonPhrase ?? ""));
                }
                if (response.Content.Headers.ContentLength > MaxBytes)
                {
                    throw new ScriptImportException(await Text.DownloadTooLargeAsync(megabytes: MaxMegabytes));
                }

                await using (Stream body = await response.Content.ReadAsStreamAsync(cancellationToken))
                {
                    await CopyCappedAsync(body, buffer, cancellationToken);
                }

                Uri finalUri = response.RequestMessage?.RequestUri ?? uri;
                download = new DownloadedFile(buffer, DownloadedFileName(response.Content.Headers.ContentDisposition, finalUri), response.Content.Headers.ContentType?.MediaType);
            }
            catch (HttpRequestException exception)
            {
                // ConnectAsync refuses link-local addresses with a BlockedHostException wrapped by HttpClient
                string reason = exception.InnerException is BlockedHostException blocked ? await Text.UnreachableAsync(host: blocked.Host) : exception.Message;
                throw new ScriptImportException(await Text.DownloadFailedAsync(reason: reason), exception);
            }
            catch (IOException exception)
            {
                throw new ScriptImportException(await Text.DownloadFailedAsync(reason: exception.Message), exception);
            }
            catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested)
            {
                throw new ScriptImportException(await Text.TimedOutAsync(), exception);
            }
            finally
            {
                if (download is null)
                {
                    await buffer.DisposeAsync();
                }
            }

            return download;
        }

        private sealed record DownloadedFile(MemoryStream Content, string FileName, string? MediaType);

        /// <summary>Refused address, thrown by <see cref="ConnectAsync"/> (no request there): translated by <see cref="DownloadAsync"/>.</summary>
        public sealed class BlockedHostException(string host) : Exception(host)
        {
            public string Host { get; } = host;
        }

        /// <summary>
        /// Connects the download client, refusing link-local addresses (169.254.0.0/16, fe80::/10) after DNS
        /// resolution and on every redirection: they host cloud metadata services (credentials).
        /// </summary>
        public static async ValueTask<Stream> ConnectAsync(SocketsHttpConnectionContext context, CancellationToken cancellationToken)
        {
            IPAddress[] addresses = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, cancellationToken);
            IPAddress[] allowed = addresses.Where(address => !IsBlocked(address)).ToArray();
            if (allowed.Length == 0)
            {
                throw new BlockedHostException(context.DnsEndPoint.Host);
            }

            Socket socket = new(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try
            {
                await socket.ConnectAsync(allowed, context.DnsEndPoint.Port, cancellationToken);
            }
            catch
            {
                socket.Dispose();
                throw;
            }

            return new NetworkStream(socket, ownsSocket: true);
        }

        private static bool IsBlocked(IPAddress address)
        {
            IPAddress ip = address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
            byte[] bytes = ip.GetAddressBytes();
            return ip.Equals(IPAddress.Any) || ip.Equals(IPAddress.IPv6Any) || ip.IsIPv6LinkLocal
                || (ip.AddressFamily == AddressFamily.InterNetwork && bytes[0] == 169 && bytes[1] == 254);
        }

        private static bool IsZip(MemoryStream buffer)
        {
            byte[] bytes = buffer.GetBuffer();
            return buffer.Length >= 4 && bytes[0] == 'P' && bytes[1] == 'K'
                && ((bytes[2] == 3 && bytes[3] == 4) || (bytes[2] == 5 && bytes[3] == 6));
        }

        /// <summary>7z signature: <c>37 7A BC AF 27 1C</c>.</summary>
        private static bool IsSevenZip(MemoryStream buffer)
        {
            byte[] bytes = buffer.GetBuffer();
            return buffer.Length >= 6 && bytes[0] == 0x37 && bytes[1] == 0x7A && bytes[2] == 0xBC
                && bytes[3] == 0xAF && bytes[4] == 0x27 && bytes[5] == 0x1C;
        }

        private static string DownloadedFileName(ContentDispositionHeaderValue? disposition, Uri uri)
        {
            string? fromHeader = (disposition?.FileNameStar ?? disposition?.FileName)?.Trim('"');
            string fromPath = Uri.UnescapeDataString(uri.Segments.LastOrDefault() ?? string.Empty).Trim('/');
            string name = Path.GetFileName(string.IsNullOrWhiteSpace(fromHeader) ? fromPath : fromHeader);
            return string.IsNullOrWhiteSpace(name) ? "script.sql" : name;
        }

        private async Task CopyCappedAsync(Stream source, Stream destination, CancellationToken cancellationToken)
        {
            byte[] chunk = new byte[81920];
            long total = 0;
            int read;
            while ((read = await source.ReadAsync(chunk, cancellationToken)) > 0)
            {
                total += read;
                if (total > MaxBytes)
                {
                    throw new ScriptImportException(await Text.DownloadTooLargeAsync(megabytes: MaxMegabytes));
                }
                await destination.WriteAsync(chunk.AsMemory(0, read), cancellationToken);
            }
        }

        private static async Task<string> ReadTextAsync(Stream stream, CancellationToken cancellationToken)
        {
            using StreamReader reader = new(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, leaveOpen: true);
            return await reader.ReadToEndAsync(cancellationToken);
        }

        private enum ArchiveFormat
        {
            Zip,
            SevenZip,
        }

        [GeneratedRegex("[^a-zA-Z0-9_.-]")]
        private static partial Regex InvalidFileNameChars();

        /// <summary>Names the scripts like the editor expects (letters, digits, <c>_ . -</c>, <c>.sql</c>) and enforces the limits.</summary>
        private sealed class ScriptCollector(bool rootOnly, Translations.HomeNamespace.ImportErrorsGroup messages)
        {
            private readonly List<ImportedScript> _scripts = [];
            private readonly HashSet<string> _names = new(StringComparer.OrdinalIgnoreCase);
            private long _totalBytes;

            /// <summary>
            /// Adds the .sql entries of a zip or 7z archive (SharpCompress for both), sorted by path. Entries are
            /// decompressed once, in archive order: a solid 7z (one compressed block for many files) would otherwise be
            /// decompressed again for each entry. Password-protected archives are refused.
            /// </summary>
            public void AddArchive(string archiveName, MemoryStream buffer, ArchiveFormat format)
            {
                string formatName = format == ArchiveFormat.Zip ? "zip" : "7z";
                buffer.Position = 0;
                try
                {
                    ReaderOptions options = new() { LeaveStreamOpen = true };
                    using IArchive archive = format == ArchiveFormat.Zip
                        ? ZipArchive.OpenArchive(buffer, options)
                        : SevenZipArchive.OpenArchive(buffer, options);
                    List<(string Path, string Content, long Length)> found = [];
                    long foundBytes = 0;
                    foreach ((IEntry entry, Func<Stream> open) in EntriesInOrder(archive, format))
                    {
                        string path = NormalizePath(entry.Key ?? string.Empty);
                        if (!entry.IsDirectory && IsWanted(path))
                        {
                            if (entry.IsEncrypted)
                            {
                                throw new ScriptImportException(messages.PasswordProtected(archive: archiveName));
                            }

                            CheckLimits(_scripts.Count + found.Count, _totalBytes + foundBytes + entry.Size);
                            using MemoryStream content = new();
                            using (Stream entryStream = open())
                            {
                                // The declared size can lie (archive bomb): never decompress past the limit
                                CopyCapped(entryStream, content, MaxBytes - _totalBytes - foundBytes);
                            }

                            content.Position = 0;
                            using StreamReader text = new(content, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
                            found.Add((path, text.ReadToEnd(), content.Length));
                            foundBytes += content.Length;
                        }
                    }

                    foreach ((string path, string text, long length) in found.OrderBy(f => f.Path, StringComparer.OrdinalIgnoreCase))
                    {
                        // A script in a folder keeps the folder in its name: migrations/001.sql → migrations_001.sql
                        AddScript(path.Replace('/', '_'), text, length);
                    }
                }
                catch (CryptographicException)
                {
                    // Encrypted file names (7z -mhe=on): the archive cannot even be listed without the password
                    throw new ScriptImportException(messages.PasswordProtected(archive: archiveName));
                }
                catch (Exception exception) when (exception is SharpCompressException or InvalidOperationException or IOException
                    or NotSupportedException or IndexOutOfRangeException or ArgumentException)
                {
                    throw new ScriptImportException(messages.InvalidArchive(archive: archiveName, format: formatName, reason: exception.Message));
                }
            }

            /// <summary>
            /// The entries in archive order with a way to read each: a 7z through one reader (sequential decompression),
            /// a zip entry by entry (SharpCompress only reads solid archives sequentially).
            /// </summary>
            private static IEnumerable<(IEntry Entry, Func<Stream> Open)> EntriesInOrder(IArchive archive, ArchiveFormat format)
            {
                if (format == ArchiveFormat.SevenZip || archive.IsSolid)
                {
                    using IReader reader = archive.ExtractAllEntries();
                    while (reader.MoveToNextEntry())
                    {
                        yield return (reader.Entry, reader.OpenEntryStream);
                    }
                }
                else
                {
                    foreach (IArchiveEntry entry in archive.Entries)
                    {
                        yield return (entry, entry.OpenEntryStream);
                    }
                }
            }

            public void AddScript(string fileName, string content, long length)
            {
                EnsureRoom(length);
                _totalBytes += length;
                _scripts.Add(new ImportedScript { Name = UniqueName(fileName), Content = content });
            }

            public ScriptImportResult ToResult(IReadOnlyList<string> skipped)
            {
                if (_scripts.Count == 0 && skipped.Count == 0)
                {
                    throw new ScriptImportException(rootOnly ? messages.NoScriptAtRoot() : messages.NoScript());
                }

                return new ScriptImportResult { Scripts = _scripts, Skipped = skipped };
            }

            private bool IsWanted(string path)
            {
                return path.EndsWith(".sql", StringComparison.OrdinalIgnoreCase)
                    && !path.StartsWith("__MACOSX/", StringComparison.Ordinal)
                    && (!rootOnly || !path.Contains('/'));
            }

            private static string NormalizePath(string path)
            {
                return path.Replace('\\', '/').TrimStart('/');
            }

            private void EnsureRoom(long length)
            {
                CheckLimits(_scripts.Count, _totalBytes + length);
            }

            private void CheckLimits(int scriptCount, long totalBytes)
            {
                if (scriptCount >= MaxScripts)
                {
                    throw new ScriptImportException(messages.TooManyScripts(max: MaxScripts));
                }
                if (totalBytes > MaxBytes)
                {
                    throw new ScriptImportException(messages.TotalTooLarge(megabytes: MaxMegabytes));
                }
            }

            private void CopyCapped(Stream source, Stream destination, long maxBytes)
            {
                byte[] chunk = new byte[81920];
                long total = 0;
                int read;
                while ((read = source.Read(chunk)) > 0)
                {
                    total += read;
                    if (total > maxBytes)
                    {
                        throw new ScriptImportException(messages.TotalTooLarge(megabytes: MaxMegabytes));
                    }
                    destination.Write(chunk, 0, read);
                }
            }

            private string UniqueName(string fileName)
            {
                string stem = InvalidFileNameChars().Replace(fileName[..^4], "_");
                string candidate = $"{stem}.sql";
                for (int suffix = 2; !_names.Add(candidate); suffix++)
                {
                    candidate = $"{stem}-{suffix}.sql";
                }

                return candidate;
            }
        }
    }
}
