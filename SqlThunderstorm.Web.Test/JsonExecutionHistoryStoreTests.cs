using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SqlThunderstorm.Web.Models.Configuration;
using SqlThunderstorm.Web.Models.History;
using SqlThunderstorm.Web.Services;

namespace SqlThunderstorm.Web.Test
{
    /// <summary>
    /// <see cref="JsonExecutionHistoryStore"/> keeps the account that ran an execution and still reads
    /// the executions stored before that property existed.
    /// </summary>
    public sealed class JsonExecutionHistoryStoreTests : IDisposable
    {
        private readonly string _directory = Path.Combine(Path.GetTempPath(), $"sqlthunderstorm-tests-{Guid.NewGuid():N}");

        public JsonExecutionHistoryStoreTests()
        {
            Directory.CreateDirectory(_directory);
        }

        public void Dispose()
        {
            Directory.Delete(_directory, recursive: true);
        }

        private JsonExecutionHistoryStore CreateStore()
        {
            return new JsonExecutionHistoryStore(
                Options.Create(new HistoryOptions { Path = "history" }),
                new TestHostEnvironment(_directory),
                TimeProvider.System,
                NullLogger<JsonExecutionHistoryStore>.Instance);
        }

        private static ExecutedScript Script(string query)
        {
            return new ExecutedScript
            {
                Source = "query.sql",
                Query = query,
                ExecutedAt = DateTimeOffset.UtcNow,
                DurationMs = 1,
                Status = ExecutionStatus.Completed,
                Error = null,
                Results = []
            };
        }

        [Fact]
        public async Task AppendAsync_WithAccount_KeepsItInRecordSummaryAndFilterText()
        {
            using JsonExecutionHistoryStore store = CreateStore();
            DateTimeOffset startedAt = DateTimeOffset.UtcNow;
            string id = store.NewId(startedAt);

            await store.AppendAsync(id, startedAt, "Billing", ["Dev"], "alice", Script("SELECT 1"), TestContext.Current.CancellationToken);

            Assert.Equal("alice", store.Get(id)?.ExecutedBy);
            ExecutionSummary summary = Assert.Single(store.List());
            Assert.Equal("alice", summary.ExecutedBy);
            Assert.Contains("alice", summary.SearchText);
        }

        [Fact]
        public void Get_FileStoredWithoutExecutedBy_ReadsNull()
        {
            using JsonExecutionHistoryStore store = CreateStore();
            DateTimeOffset startedAt = DateTimeOffset.UtcNow;
            string id = store.NewId(startedAt);
            Directory.CreateDirectory(Path.Combine(_directory, "history"));
            File.WriteAllText(Path.Combine(_directory, "history", $"{id}.json"), $$"""
                { "id": "{{id}}", "startedAt": "{{startedAt:O}}", "group": "Billing", "environments": [ "Dev" ],
                  "scripts": [ { "source": "query.sql", "query": "SELECT 1", "executedAt": "{{startedAt:O}}", "durationMs": 1,
                                 "status": "Completed", "error": null, "results": [] } ] }
                """);

            ExecutionRecord? record = store.Get(id);

            Assert.NotNull(record);
            Assert.Null(record.ExecutedBy);
            Assert.Null(Assert.Single(store.List()).ExecutedBy);
        }
    }
}
