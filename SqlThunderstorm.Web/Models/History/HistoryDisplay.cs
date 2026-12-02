using System.Globalization;
using Humanizer;

namespace SqlThunderstorm.Web.Models.History
{
    /// <summary>Formatting helpers shared by the History views.</summary>
    public static class HistoryDisplay
    {
        /// <summary>Date in the browser's time zone; suffixed with "UTC" when that zone is unknown.</summary>
        public static string LocalTime(DateTimeOffset value, TimeZoneInfo timeZone, string format)
        {
            string text = TimeZoneInfo.ConvertTime(value, timeZone).ToString(format, CultureInfo.InvariantCulture);
            string result = timeZone.Equals(TimeZoneInfo.Utc) ? $"{text} UTC" : text;

            return result;
        }

        public static string FormatSize(long bytes)
        {
            // Humanizer prints 0 as "0 b" (bits)
            string text = bytes <= 0 ? "0 B" : bytes.Bytes().Humanize("0.#");

            return text;
        }

        public static string FormatDuration(long ms)
        {
            string text = ms < 1000 ? $"{ms} ms" : $"{(ms / 1000d).ToString("0.00", CultureInfo.InvariantCulture)} s";

            return text;
        }

        public static string StatusDotClass(ExecutionStatus status, int errorCount)
        {
            string css = status == ExecutionStatus.Failed || errorCount > 0
                ? "qs-dot-error"
                : status == ExecutionStatus.Stopped ? "qs-dot-stopped" : "qs-dot-ok";

            return css;
        }
    }
}
