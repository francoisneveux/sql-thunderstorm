namespace SqlThunderstorm.Web.Models.Configuration
{
    /// <summary>Bound from <c>SqlThunderstorm:History</c>.</summary>
    public class HistoryOptions
    {
        public const string SectionName = "SqlThunderstorm:History";

        /// <summary>Directory of the execution files, relative to the content root.</summary>
        public string Path { get; set; } = "data/history";

        /// <summary>How many days an execution is kept before being purged (minimum 1).</summary>
        public int RetentionDays { get; set; } = 7;
    }
}
