using I18Next.Net;
using Microsoft.AspNetCore.Mvc;
using SqlThunderstorm.Web.Localization;
using SqlThunderstorm.Web.Models.History;
using SqlThunderstorm.Web.Services;

namespace SqlThunderstorm.Web.Controllers
{
    /// <summary>
    /// Master-detail view of the stored executions: the sidebar lists them newest first (GET filter
    /// <c>?q=</c>), the main pane shows one execution (<c>?id=</c>). Clicking another execution loads
    /// only the <c>_Execution</c> partial (<see cref="Execution"/>) by AJAX.
    /// </summary>
    public class HistoryController(
        IExecutionHistoryStore historyStore,
        TimeProvider timeProvider,
        II18Next i18n) : Controller
    {
        public const string MessageTempDataKey = "HistoryMessage";

        private readonly IExecutionHistoryStore _historyStore = historyStore;
        private readonly TimeProvider _timeProvider = timeProvider;
        private readonly II18Next _i18n = i18n;

        [HttpGet]
        public IActionResult Index(string? id, string? q)
        {
            IReadOnlyList<ExecutionSummary> all = _historyStore.List();
            string? filter = string.IsNullOrWhiteSpace(q) ? null : q.Trim();
            List<ExecutionSummary> visible = filter is null
                ? all.ToList()
                : all.Where(s => s.SearchText.Contains(filter, StringComparison.OrdinalIgnoreCase)).ToList();

            string? selectedId = id ?? visible.FirstOrDefault()?.Id;
            ExecutionRecord? selected = selectedId is null ? null : _historyStore.Get(selectedId);
            TimeZoneInfo timeZone = ClientTimeZone.From(Request);
            DateTimeOffset now = _timeProvider.GetUtcNow();

            HistoryViewModel model = new()
            {
                Executions = visible,
                TotalCount = all.Count,
                TotalSizeBytes = all.Sum(s => s.SizeBytes),
                Filter = filter,
                Retention = _historyStore.Retention,
                Message = TempData[MessageTempDataKey] as string,
                TimeZone = timeZone,
                Now = now,
                Detail = selected is null ? null : BuildDetail(selected, all, timeZone, now)
            };

            return View(model);
        }

        [HttpGet]
        public IActionResult Execution(string id)
        {
            ExecutionRecord? execution = _historyStore.Get(id);
            IActionResult result = execution is null
                ? NotFound()
                : PartialView("_Execution", BuildDetail(execution, _historyStore.List(), ClientTimeZone.From(Request), _timeProvider.GetUtcNow()));

            return result;
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Purge(PurgeHistoryForm form, CancellationToken cancellationToken)
        {
            // Days (1..retention) is validated by PurgeHistoryForm; the global filter rejects an invalid form
            PurgeResult purged = await _historyStore.PurgeAsync(form.All ? null : TimeSpan.FromDays(form.Days!.Value), cancellationToken);
            Translations.HistoryNamespace text = _i18n.History();
            string executions = await text.ExecutionCountAsync(purged.Count);
            string size = HistoryDisplay.FormatSize(purged.SizeBytes);
            string message;
            if (form.All)
            {
                message = purged.Count == 0 ? await text.PurgedNoneAsync() : await text.PurgedAsync(executions: executions, size: size);
            }
            else
            {
                string days = await text.DayCountAsync(form.Days!.Value);
                message = purged.Count == 0
                    ? await text.PurgedNoneOlderAsync(days: days)
                    : await text.PurgedOlderAsync(executions: executions, days: days, size: size);
            }

            TempData[MessageTempDataKey] = message;

            return RedirectToAction(nameof(Index));
        }

        private ExecutionDetailViewModel BuildDetail(ExecutionRecord execution, IReadOnlyList<ExecutionSummary> summaries, TimeZoneInfo timeZone, DateTimeOffset now)
        {
            ExecutionDetailViewModel detail = new()
            {
                Execution = execution,
                Retention = _historyStore.Retention,
                SizeBytes = summaries.FirstOrDefault(s => s.Id == execution.Id)?.SizeBytes ?? 0,
                TimeZone = timeZone,
                Now = now
            };

            return detail;
        }
    }
}
