namespace SqlThunderstorm.Web.Services
{
    public static class HttpRequestExtensions
    {
        private const string TimeZoneCookieName = "sqlthunderstorm.tz";

        public static TimeZoneInfo GetClientTimeZone(this HttpRequest request)
        {
            TimeZoneInfo timeZone = TimeZoneInfo.Utc;
            string? id = request.Cookies[TimeZoneCookieName];

            if (!string.IsNullOrWhiteSpace(id) && TimeZoneInfo.TryFindSystemTimeZoneById(id, out TimeZoneInfo? found))
            {
                timeZone = found;
            }

            return timeZone;
        }
    }

    public static class ConfigurationStoreExtensions
    {
        public static bool IsAuthEnabled(this ISqlThunderstormConfigurationStore store)
            => store.Current.Users.Length > 0;
    }
}
