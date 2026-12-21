using SqlThunderstorm.Web.Models.History;

namespace SqlThunderstorm.Web.Services
{
    /// <summary>Server-side store of executions and their results, purged after <see cref="Retention"/>.</summary>
    public interface IExecutionHistoryStore
    {
        string DirectoryPath { get; }

        TimeSpan Retention { get; }

        /// <summary>Creates the id of a new execution started at <paramref name="startedAt"/>.</summary>
        string NewId(DateTimeOffset startedAt);

        /// <summary>Non-expired executions, newest first.</summary>
        IReadOnlyList<ExecutionSummary> List();

        ExecutionRecord? Get(string id);

        /// <summary>Adds a script to the execution <paramref name="id"/>, creating the execution if needed (<paramref name="executedBy"/>: the signed-in account, null while public).</summary>
        Task AppendAsync(string id, DateTimeOffset startedAt, string group, IReadOnlyList<string> environments, string? executedBy, ExecutedScript script, CancellationToken cancellationToken);

        /// <summary>Deletes the executions started more than <paramref name="olderThan"/> ago, or all of them when null.</summary>
        Task<PurgeResult> PurgeAsync(TimeSpan? olderThan, CancellationToken cancellationToken);

        /// <summary>Deletes the executions older than the retention. Returns the number deleted.</summary>
        Task<int> PurgeExpiredAsync(CancellationToken cancellationToken);
    }
}
