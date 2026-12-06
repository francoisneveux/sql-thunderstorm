using MySqlConnector;
using System.Globalization;

namespace SqlThunderstorm.Infrastructure.MySql.Service
{
    /// <summary>
    /// Converts a value read by MySqlConnector into one the rest of the application (SignalR, history JSON,
    /// CSV/JSON/XLSX exports) already handles: scalar .NET types pass through, binary values (BLOB, BINARY,
    /// GEOMETRY…) become <c>0x…</c> hex like MySQL prints them, and a zero or partial DATETIME
    /// (<c>0000-00-00</c>) becomes its MySQL text.
    /// </summary>
    public static class MySqlValueConverter
    {
        public static object? Convert(object? value)
        {
            object? result = value switch
            {
                null or DBNull => null,
                string or bool or char or Guid or TimeSpan or DateOnly or TimeOnly => value,
                sbyte or byte or short or ushort or int or uint or long or ulong or float or double or decimal => value,
                DateTime or DateTimeOffset => value,
                MySqlDateTime dateTime => dateTime.IsValidDateTime ? dateTime.GetDateTime() : FormatDateTime(dateTime),
                MySqlDecimal number => number.ToString(),
                byte[] bytes => $"0x{System.Convert.ToHexString(bytes)}",
                IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
                _ => value.ToString()
            };

            return result;
        }

        /// <summary>MySQL text of a DATETIME that is not a valid <see cref="DateTime"/>, e.g. <c>0000-00-00 00:00:00</c>.</summary>
        public static string FormatDateTime(MySqlDateTime dateTime)
        {
            string text = $"{dateTime.Year:D4}-{dateTime.Month:D2}-{dateTime.Day:D2} {dateTime.Hour:D2}:{dateTime.Minute:D2}:{dateTime.Second:D2}";
            if (dateTime.Microsecond != 0)
            {
                text = $"{text}.{dateTime.Microsecond:D6}";
            }

            return text;
        }
    }
}
