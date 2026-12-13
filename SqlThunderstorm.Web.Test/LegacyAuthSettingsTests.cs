using Microsoft.Extensions.Configuration;
using SqlThunderstorm.Web.Services;

namespace SqlThunderstorm.Web.Test
{
    /// <summary>
    /// <see cref="LegacyAuthSettings"/> spots the former account settings (now ignored) so the startup can warn that an
    /// upgraded instance is public until an Admin is created in Settings &gt; Users.
    /// </summary>
    public class LegacyAuthSettingsTests
    {
        private static IConfiguration Configuration(Dictionary<string, string?> values)
        {
            return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        }

        [Fact]
        public void Find_FormerAccountSettings_AreListed()
        {
            IConfiguration configuration = Configuration(new Dictionary<string, string?>
            {
                ["SqlThunderstorm:Auth:Enabled"] = "true",
                ["SqlThunderstorm:Auth:Password"] = "secret",
                ["SqlThunderstorm:Auth:Users:0:Username"] = "analyst",
                ["SqlThunderstorm:Auth:SessionHours"] = "8"
            });

            Assert.Equal(new[] { "SqlThunderstorm:Auth:Enabled", "SqlThunderstorm:Auth:Password", "SqlThunderstorm:Auth:Users" }, LegacyAuthSettings.Find(configuration));
        }

        [Fact]
        public void Find_OnlySessionHoursOrEmptyValues_ListsNothing()
        {
            IConfiguration configuration = Configuration(new Dictionary<string, string?>
            {
                ["SqlThunderstorm:Auth:SessionHours"] = "8",
                ["SqlThunderstorm:Auth:Username"] = "",
                ["SqlThunderstorm:Auth:Enabled"] = "false"
            });

            Assert.Empty(LegacyAuthSettings.Find(configuration));
        }
    }
}
