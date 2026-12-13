using Humanizer;
using Microsoft.AspNetCore.Mvc;
using SqlThunderstorm.Domain.Entities;
using SqlThunderstorm.Domain.Services;
using SqlThunderstorm.Web.Models.Configuration;
using SqlThunderstorm.Web.Models.History;
using SqlThunderstorm.Web.Models.QueryExecution;
using SqlThunderstorm.Web.Services;

namespace SqlThunderstorm.Web.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class QueryExecutionController(
        ISqlService sqlService,
        DatabaseResolver resolver,
        IExecutionHistoryStore historyStore,
        TimeProvider timeProvider) : ControllerBase
    {
        private const string ApiSource = "(api)";

        [HttpPost("execute")]
        public async Task<IActionResult> ExecuteQuery([FromBody] ExecuteQueryRequest request)
        {
            (List<EnvironmentConfiguration> Environments, List<(Database Database, string Environment)> Databases)? resolved = resolver.Resolve(request.Group, request.Environments);
            if (resolved is null)
            {
                return BadRequest(new { error = "No databases available for the selected group and environments" });
            }

            List<(Database Database, string Environment)> databases = resolved.Value.Databases;
            DateTimeOffset startedAt = timeProvider.GetUtcNow();

            DataResult[] results = await sqlService.ExecuteSqlAsync(
                request.Query,
                databases.Select(d => d.Database),
                CancellationToken.None);

            QueryResult[] response = results.Select((r, index) => new QueryResult
            {
                Environment = databases[index].Environment,
                Database = r.Database.DatabaseName,
                Server = r.Database.Server.HostName,
                Message = r.ErrorMessage
                    ?? (r.RecordsAffected.HasValue
                        ? $"{"row".ToQuantity(r.RecordsAffected.Value)} affected"
                        : null),
                IsError = r.ErrorMessage is not null,
                Source = null,
                Tables = r.Tables,
                DurationMs = (long)r.Duration.TotalMilliseconds,
            }).ToArray();

            await historyStore.AppendAsync(historyStore.NewId(startedAt), startedAt, request.Group, request.Environments,
                User.Identity?.IsAuthenticated == true ? User.Identity.Name : null, new ExecutedScript
            {
                Source = ApiSource,
                Query = request.Query,
                ExecutedAt = startedAt,
                DurationMs = (long)(timeProvider.GetUtcNow() - startedAt).TotalMilliseconds,
                Status = ExecutionStatus.Completed,
                Error = null,
                Results = response
            }, HttpContext.RequestAborted);

            return Ok(response);
        }
    }
}
