namespace SqlThunderstorm.Web.Services
{
    /// <summary>
    /// Former account settings (<c>SqlThunderstorm:Auth:Enabled/Username/Password/Role/Users</c>, from the
    /// <c>SQLTHUNDERSTORM_AUTH_*</c> variables) that are now ignored: an instance upgraded with them is public until an
    /// Admin is created in Settings &gt; Users, so the startup warns about them.
    /// </summary>
    public static class LegacyAuthSettings
    {
        private static readonly string[] Keys = ["Enabled", "Username", "Password", "Role", "Users"];

        /// <summary>The former settings present with a meaningful value (an empty value or <c>Enabled=false</c> is ignored).</summary>
        public static IReadOnlyList<string> Find(IConfiguration configuration)
        {
            return Keys
                .Select(key => configuration.GetSection($"SqlThunderstorm:Auth:{key}"))
                .Where(section => section.GetChildren().Any() || IsMeaningful(section))
                .Select(section => section.Path)
                .ToList();
        }

        private static bool IsMeaningful(IConfigurationSection section)
        {
            bool meaningful = !string.IsNullOrEmpty(section.Value)
                && !(section.Key == "Enabled" && bool.TryParse(section.Value, out bool enabled) && !enabled);

            return meaningful;
        }
    }
}
