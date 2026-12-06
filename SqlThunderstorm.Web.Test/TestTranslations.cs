using I18Next.Net;
using I18Next.Net.Extensions;
using Microsoft.Extensions.DependencyInjection;
using SqlThunderstorm.Web.Localization;

namespace SqlThunderstorm.Web.Test
{
    /// <summary>
    /// The application's translations (<c>locales/</c>, copied next to the test binaries), without language detection:
    /// <see cref="English"/> always translates into English whatever the culture of the machine running the tests.
    /// </summary>
    public static class TestTranslations
    {
        public static II18Next English { get; } = Create();

        private static II18Next Create()
        {
            ServiceCollection services = new();
            services.AddI18NextLocalization(i18N => LocalizationSetup.ConfigureTranslations(i18N));
            II18Next i18N = services.BuildServiceProvider().GetRequiredService<II18Next>();

            return i18N;
        }
    }
}
