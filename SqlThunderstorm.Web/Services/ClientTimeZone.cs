namespace SqlThunderstorm.Web.Services
{
    /// <summary>
    /// Time zone of the browser, sent in the <c>sqlthunderstorm.tz</c> cookie (IANA id, written by the
    /// script in <c>_Layout.cshtml</c>), so dates are rendered server-side in the user's local time.
    /// </summary>
    public static class ClientTimeZone
    {
        public const string CookieName = "sqlthunderstorm.tz";

        public static TimeZoneInfo From(HttpRequest request)
        {
            TimeZoneInfo timeZone = TimeZoneInfo.Utc;
            string? id = request.Cookies[CookieName];

            if (!string.IsNullOrWhiteSpace(id) && TimeZoneInfo.TryFindSystemTimeZoneById(id, out TimeZoneInfo? found))
            {
                timeZone = found;
            }

            return timeZone;
        }
    }
}
