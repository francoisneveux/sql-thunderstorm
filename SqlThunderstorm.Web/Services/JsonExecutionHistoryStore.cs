using Microsoft.Extensions.Options;
using SqlThunderstorm.Web.Models.Configuration;
using SqlThunderstorm.Web.Models.History;
using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using System.Text.RegularExpressions;

namespace SqlThunderstorm.Web.Services
{
    /// <summary>
    /// One JSON file per execution in <see cref="HistoryOptions.Path"/> (default <c>data/history</c>
    /// under the content root). The file name starts with the UTC start time
    /// (<c>yyyyMMddHHmmssfff-xxxxxxxx.json</c>), so expiry is decided from the name alone.
    /// Summaries are kept in memory, loaded from the directory on first use.
    /// </summary>
    public sealed partial class JsonExecutionHistoryStore(
        IOptions<HistoryOptions> options,
        IHostEnvironment hostEnvironment,
        TimeProvider timeProvider,
        ILogger<JsonExecutionHistoryStore> logger) : IExecutionHistoryStore, IDisposable
    {
        private const string TimestampFormat = "yyyyMMddHHmmssfff";
        private const string FileExtension = ".json";

        private static readonly JsonSerializerOptions SerializerOptions = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = true,
            Converters = { new JsonStringEnumConverter() },
            // Executions stored before ExecutedBy existed lack it: read it as optional (null)
            TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { MakeExecutedByOptional } }
        };

        private readonly string _directoryPath = Path.GetFullPath(options.Value.Path, hostEnvironment.ContentRootPath);
        private readonly TimeSpan _retention = TimeSpan.FromDays(Math.Max(1, options.Value.RetentionDays));
        private readonly SemaphoreSlim _writeLock = new(1, 1);
        private readonly Lock _loadLock = new();
        private volatile ConcurrentDictionary<string, ExecutionSummary>? _summaries;

        public string DirectoryPath => _directoryPath;

        public TimeSpan Retention => _retention;

        public string NewId(DateTimeOffset startedAt)
        {
            string id = $"{startedAt.UtcDateTime.ToString(TimestampFormat, CultureInfo.InvariantCulture)}-{Guid.NewGuid():N}"[..(TimestampFormat.Length + 9)];

            return id;
        }

        public IReadOnlyList<ExecutionSummary> List()
        {
            DateTimeOffset threshold = ExpiryThreshold();
            List<ExecutionSummary> summaries = Summaries().Values
                .Where(s => s.StartedAt >= threshold)
                .OrderByDescending(s => s.StartedAt)
                .ToList();

            return summaries;
        }

        public ExecutionRecord? Get(string id)
        {
            ExecutionRecord? record = null;

            if (IsValidId(id) && Summaries().TryGetValue(id, out ExecutionSummary? summary) && summary.StartedAt >= ExpiryThreshold())
            {
                record = ReadFile(FilePathOf(id));
            }

            return record;
        }

        public async Task AppendAsync(string id, DateTimeOffset startedAt, string group, IReadOnlyList<string> environments, string? executedBy, ExecutedScript script, CancellationToken cancellationToken)
        {
            if (!IsValidId(id))
            {
                throw new ArgumentException($"Invalid execution id '{id}'", nameof(id));
            }

            await _writeLock.WaitAsync(cancellationToken);
            try
            {
                string filePath = FilePathOf(id);
                ExecutionRecord? existing = Summaries().ContainsKey(id) ? ReadFile(filePath) : null;
                ExecutionRecord record = existing is null
                    ? new ExecutionRecord { Id = id, StartedAt = startedAt, Group = group, Environments = environments, ExecutedBy = executedBy, Scripts = [script] }
                    : existing with { Scripts = [.. existing.Scripts, script] };

                Directory.CreateDirectory(_directoryPath);
                string tempPath = $"{filePath}.tmp";
                await using (FileStream stream = File.Create(tempPath))
                {
                    await JsonSerializer.SerializeAsync(stream, record, SerializerOptions, cancellationToken);
                }
                File.Move(tempPath, filePath, overwrite: true);

                Summaries()[id] = Summarize(record, new FileInfo(filePath).Length);
            }
            finally
            {
                _writeLock.Release();
            }
        }

        public async Task<int> PurgeExpiredAsync(CancellationToken cancellationToken)
        {
            PurgeResult result = await DeleteStartedBeforeAsync(ExpiryThreshold(), cancellationToken);

            return result.Count;
        }

        public async Task<PurgeResult> PurgeAsync(TimeSpan? olderThan, CancellationToken cancellationToken)
        {
            DateTimeOffset threshold = olderThan is null ? DateTimeOffset.MaxValue : timeProvider.GetUtcNow() - olderThan.Value;
            PurgeResult result = await DeleteStartedBeforeAsync(threshold, cancellationToken);
            logger.LogInformation("{Count} execution(s) purged on request ({SizeBytes} bytes)", result.Count, result.SizeBytes);

            return result;
        }

        private async Task<PurgeResult> DeleteStartedBeforeAsync(DateTimeOffset threshold, CancellationToken cancellationToken)
        {
            int deleted = 0;
            long freed = 0;

            await _writeLock.WaitAsync(cancellationToken);
            try
            {
                if (Directory.Exists(_directoryPath))
                {
                    foreach (string filePath in Directory.EnumerateFiles(_directoryPath, $"*{FileExtension}"))
                    {
                        string id = Path.GetFileNameWithoutExtension(filePath);
                        DateTimeOffset? startedAt = StartedAtOf(id);

                        if (startedAt is not null && startedAt < threshold)
                        {
                            try
                            {
                                long size = new FileInfo(filePath).Length;
                                File.Delete(filePath);
                                Summaries().TryRemove(id, out _);
                                deleted++;
                                freed += size;
                            }
                            catch (IOException ex)
                            {
                                logger.LogWarning(ex, "Could not delete execution {FilePath}", filePath);
                            }
                        }
                    }
                }
            }
            finally
            {
                _writeLock.Release();
            }

            PurgeResult result = new() { Count = deleted, SizeBytes = freed };

            return result;
        }

        public void Dispose()
        {
            _writeLock.Dispose();
        }

        private ConcurrentDictionary<string, ExecutionSummary> Summaries()
        {
            ConcurrentDictionary<string, ExecutionSummary>? summaries = _summaries;

            if (summaries is null)
            {
                lock (_loadLock)
                {
                    summaries = _summaries ?? LoadSummaries();
                    _summaries = summaries;
                }
            }

            return summaries;
        }

        private ConcurrentDictionary<string, ExecutionSummary> LoadSummaries()
        {
            ConcurrentDictionary<string, ExecutionSummary> summaries = new();

            if (Directory.Exists(_directoryPath))
            {
                foreach (string filePath in Directory.EnumerateFiles(_directoryPath, $"*{FileExtension}"))
                {
                    ExecutionRecord? record = IsValidId(Path.GetFileNameWithoutExtension(filePath)) ? ReadFile(filePath) : null;
                    if (record is not null)
                    {
                        summaries[record.Id] = Summarize(record, new FileInfo(filePath).Length);
                    }
                }
            }

            logger.LogInformation("{Count} execution(s) loaded from {DirectoryPath}", summaries.Count, _directoryPath);

            return summaries;
        }

        private ExecutionRecord? ReadFile(string filePath)
        {
            ExecutionRecord? record = null;

            try
            {
                if (File.Exists(filePath))
                {
                    using FileStream stream = File.OpenRead(filePath);
                    record = JsonSerializer.Deserialize<ExecutionRecord>(stream, SerializerOptions);
                }
            }
            catch (Exception ex) when (ex is IOException or JsonException)
            {
                logger.LogWarning(ex, "Could not read execution {FilePath}", filePath);
            }

            return record;
        }

        private static ExecutionSummary Summarize(ExecutionRecord record, long sizeBytes)
        {
            ExecutionStatus executionStatus = record.Scripts.Any(s => s.Status == ExecutionStatus.Stopped)
                ? ExecutionStatus.Stopped
                : ExecutionStatus.Completed;
            ExecutionStatus status = record.Scripts.Any(s => s.Status == ExecutionStatus.Failed)
                ? ExecutionStatus.Failed
                : executionStatus;

            IEnumerable<string> searchParts = [record.Group, .. record.Environments, record.ExecutedBy ?? "", .. record.Scripts.Select(s => s.Source), .. record.Scripts.Select(s => s.Query)];

            ExecutionSummary summary = new()
            {
                Id = record.Id,
                StartedAt = record.StartedAt,
                Group = record.Group,
                Environments = record.Environments,
                ExecutedBy = record.ExecutedBy,
                Sources = record.Scripts.Select(s => s.Source).ToList(),
                TargetCount = record.Scripts.Sum(s => s.Results.Count),
                ErrorCount = record.Scripts.Sum(s => s.Results.Count(r => r.IsError)),
                Status = status,
                SizeBytes = sizeBytes,
                SearchText = string.Join('\n', searchParts)
            };

            return summary;
        }

        private static void MakeExecutedByOptional(JsonTypeInfo typeInfo)
        {
            if (typeInfo.Type == typeof(ExecutionRecord))
            {
                foreach (JsonPropertyInfo property in typeInfo.Properties.Where(p => p.Name == "executedBy"))
                {
                    property.IsRequired = false;
                }
            }
        }

        private DateTimeOffset ExpiryThreshold()
        {
            DateTimeOffset threshold = timeProvider.GetUtcNow() - _retention;

            return threshold;
        }

        private string FilePathOf(string id)
        {
            string filePath = Path.Combine(_directoryPath, $"{id}{FileExtension}");

            return filePath;
        }

        private static DateTimeOffset? StartedAtOf(string id)
        {
            DateTimeOffset? startedAt = null;

            if (IsValidId(id)
                && DateTime.TryParseExact(id[..TimestampFormat.Length], TimestampFormat, CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out DateTime parsed))
            {
                startedAt = new DateTimeOffset(parsed, TimeSpan.Zero);
            }

            return startedAt;
        }

        private static bool IsValidId(string? id)
        {
            bool valid = id is not null && IdPattern().IsMatch(id);

            return valid;
        }

        [GeneratedRegex("^[0-9]{17}-[0-9a-f]{8}$")]
        private static partial Regex IdPattern();
    }
}
