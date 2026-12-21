using I18Next.Net;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.SignalR;
using SqlThunderstorm.Domain.Entities;
using SqlThunderstorm.Domain.EventArgs;
using SqlThunderstorm.Domain.Services;
using SqlThunderstorm.Web.Localization;
using SqlThunderstorm.Web.Models.Configuration;
using SqlThunderstorm.Web.Models.History;
using SqlThunderstorm.Web.Models.QueryExecution;
using SqlThunderstorm.Web.Services;
using System.Collections.Concurrent;
using System.Threading.Channels;

namespace SqlThunderstorm.Web.Hubs
{
    public class QueryExecutionHub(
        ILogger<QueryExecutionHub> logger,
        ISqlService sqlService,
        DatabaseResolver resolver,
        IExecutionHistoryStore historyStore,
        TimeProvider timeProvider,
        II18Next i18N) : Hub
    {
        /// <summary>
        /// Language of the connection (<c>?culture=</c> of the hub URL, read by the request localization middleware):
        /// passed explicitly, results are mapped on other threads.
        /// </summary>
        private string Language => Context.GetHttpContext()?.Features.Get<IRequestCultureFeature>()?.RequestCulture.UICulture.TwoLetterISOLanguageName
            ?? AppLanguages.Default;

        private sealed class ExecutionState(string runId, DateTimeOffset startedAt)
        {
            public CancellationTokenSource Cancellation { get; } = new();
            public bool StopRequested { get; set; }

            /// <summary>History id shared by every script of one Execute click.</summary>
            public string RunId { get; } = runId;
            public DateTimeOffset StartedAt { get; } = startedAt;
        }

        private static readonly ConcurrentDictionary<string, ExecutionState> ConnectionStates = new();

        public Task BeginExecution()
        {
            ConnectionStates[Context.ConnectionId] = NewState();
            return Task.CompletedTask;
        }

        public async Task ExecuteQuery(string group, string[] environments, string query, string source)
        {
            ExecutionState state = GetState();

            if (state.StopRequested)
            {
                await Clients.Caller.SendAsync("ExecutionStopped");
                return;
            }

            (List<EnvironmentConfiguration> Environments, List<(Database Database, string Environment)> Databases)? resolved = resolver.Resolve(group, environments);
            if (resolved is null)
            {
                await Clients.Caller.SendAsync("ExecutionError", await i18N.Home().Execution.NoDatabasesAsync(language: Language));
                return;
            }

            List<(Database Database, string Environment)> databases = resolved.Value.Databases;
            string language = Language;

            Channel<QueryResult> channel = Channel.CreateUnbounded<QueryResult>();
            ConcurrentQueue<QueryResult> received = new();
            DateTimeOffset executedAt = timeProvider.GetUtcNow();
            ExecutionStatus status = ExecutionStatus.Completed;
            string? error = null;

            void OnResult(object? sender, OnResultReceivedEventArgs args)
            {
                try
                {
                    DataResult dr = args.DataResult;
                    QueryResult mapped = new QueryResult
                    {
                        Source = source,
                        Environment = databases.First(d => d.Database == dr.Database).Environment,
                        Database = dr.Database.DatabaseName,
                        Server = dr.Database.Server.HostName,
                        Message = dr.ErrorMessage
                            ?? (dr.RecordsAffected.HasValue
                                ? i18N.Results().RowsAffected(dr.RecordsAffected.Value, language: language)
                                : null),
                        IsError = dr.ErrorMessage is not null,
                        Tables = dr.Tables,
                        DurationMs = (long)dr.Duration.TotalMilliseconds
                    };
                    received.Enqueue(mapped);
                    channel.Writer.TryWrite(mapped);
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Error mapping result");
                }
            }

            sqlService.OnResultReceived += OnResult;
            try
            {
                Task streamTask = StreamResultsAsync(channel.Reader);
                await sqlService.ExecuteSqlAsync(query, databases.Select(d => d.Database), state.Cancellation.Token);
                channel.Writer.TryComplete();
                await streamTask;
                await Clients.Caller.SendAsync("ExecutionComplete");
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error executing query");
                channel.Writer.TryComplete(ex);
                if (state.Cancellation.IsCancellationRequested)
                {
                    status = ExecutionStatus.Stopped;
                    await Clients.Caller.SendAsync("ExecutionStopped");
                }
                else
                {
                    status = ExecutionStatus.Failed;
                    error = ex.Message;
                    await Clients.Caller.SendAsync("ExecutionError", ex.Message);
                }
            }
            finally
            {
                sqlService.OnResultReceived -= OnResult;
                await SaveToHistoryAsync(state, group, environments, new ExecutedScript
                {
                    Source = source,
                    Query = query,
                    ExecutedAt = executedAt,
                    DurationMs = (long)(timeProvider.GetUtcNow() - executedAt).TotalMilliseconds,
                    Status = status,
                    Error = error,
                    Results = received.ToList()
                });
            }
        }

        private async Task SaveToHistoryAsync(ExecutionState state, string group, string[] environments, ExecutedScript script)
        {
            try
            {
                await historyStore.AppendAsync(state.RunId, state.StartedAt, group, environments, ExecutedBy(), script, CancellationToken.None);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error saving execution {RunId} to history", state.RunId);
            }
        }

        /// <summary>Signed-in account of the connection, null while the application is public.</summary>
        private string? ExecutedBy()
        {
            string? name = Context.User?.Identity?.IsAuthenticated == true ? Context.User.Identity.Name : null;

            return name;
        }

        private ExecutionState NewState()
        {
            DateTimeOffset startedAt = timeProvider.GetUtcNow();
            ExecutionState state = new(historyStore.NewId(startedAt), startedAt);

            return state;
        }

        public Task StopExecution()
        {
            ExecutionState state = GetState();
            state.StopRequested = true;
            try
            {
                state.Cancellation.Cancel();
            }
            catch (ObjectDisposedException ex)
            {
                logger.LogWarning(ex, "Cancellation source already disposed for connection {ConnectionId}", Context.ConnectionId);
            }
            return Task.CompletedTask;
        }

        public override async Task OnDisconnectedAsync(Exception? exception)
        {
            if (ConnectionStates.TryRemove(Context.ConnectionId, out ExecutionState? state))
            {
                state.StopRequested = true;
                try
                {
                    state.Cancellation.Cancel();
                }
                catch (ObjectDisposedException)
                {
                }
            }
            await base.OnDisconnectedAsync(exception);
        }

        private ExecutionState GetState()
        {
            if (!ConnectionStates.TryGetValue(Context.ConnectionId, out ExecutionState? state))
            {
                state = NewState();
                ConnectionStates[Context.ConnectionId] = state;
            }
            return state;
        }

        private async Task StreamResultsAsync(ChannelReader<QueryResult> reader)
        {
            await foreach (QueryResult result in reader.ReadAllAsync())
            {
                await Clients.Caller.SendAsync("ResultReceived", result);
            }
        }
    }
}
