using System.ComponentModel.DataAnnotations;
using I18Next.Net;
using SqlThunderstorm.Web.Localization;
using SqlThunderstorm.Web.Services;

namespace SqlThunderstorm.Web.Models.History
{
    /// <summary>
    /// Purge modal of the History page: everything (<see cref="All"/>), or the executions older than
    /// <see cref="Days"/>. Days is only used, and then required, when <see cref="All"/> is false; it must
    /// be between 1 and the configured retention (<c>SqlThunderstorm:History:RetentionDays</c>).
    /// </summary>
    public class PurgeHistoryForm : IValidatableObject
    {
        public required bool All { get; init; }

        /// <summary>Not sent when "Everything" is chosen (the field is disabled).</summary>
        public required int? Days { get; init; }

        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            List<ValidationResult> results = [];
            IExecutionHistoryStore historyStore = (IExecutionHistoryStore)validationContext.GetService(typeof(IExecutionHistoryStore))!;
            II18Next i18n = (II18Next)validationContext.GetService(typeof(II18Next))!;
            int retentionDays = (int)historyStore.Retention.TotalDays;

            if (!All && (Days is null || Days < 1 || Days > retentionDays))
            {
                results.Add(new ValidationResult(i18n.History().Validation.PurgeDaysRange(max: retentionDays), [nameof(Days)]));
            }

            return results;
        }
    }
}
