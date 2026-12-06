using I18Next.Net.Backends;
using I18Next.Net.Extensions;
using I18Next.Net.Extensions.Builder;
using I18Next.Net.Plugins;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Localization.Routing;

namespace SqlThunderstorm.Web.Localization
{
    /// <summary>Registration of I18Next.Net and of the request culture (see <see cref="AppLanguages"/>).</summary>
    public static class LocalizationSetup
    {
        /// <summary>Folder of the translation files, copied next to the binaries (<c>locales/&lt;code&gt;/&lt;page&gt;.json</c>).</summary>
        public static string LocalesPath { get; } = Path.Combine(AppContext.BaseDirectory, "locales");

        /// <summary>
        /// <c>II18Next</c> (and its <c>IStringLocalizer</c>, used by the validation attributes) translating into the
        /// culture of the current request. No HTML interpolator: Razor encodes the translated text itself.
        /// </summary>
        public static IServiceCollection AddAppLocalization(this IServiceCollection services)
        {
            services.AddI18NextLocalization(i18N => ConfigureTranslations(i18N)
                .AddLanguageDetector(new ThreadLanguageDetector(AppLanguages.Default))
                .Configure(options => options.DetectLanguageOnEachTranslation = true));

            return services;
        }

        /// <summary>Backend, plurals and languages, shared with the tests (which translate into English only).</summary>
        public static I18NextBuilder ConfigureTranslations(I18NextBuilder i18N)
        {
            I18NextBuilder builder = i18N
                .AddBackend(new JsonFileBackend(LocalesPath))
                .AddPluralResolver(new DefaultPluralResolver { JsonFormatVersion = JsonFormat.Version4 })
                // A placeholder without value stays as is: the client texts (i18n.Home().Client.ToObjectAsync()) keep their
                // {{file}} for the JavaScript to fill in
                .AddInterpolator(services => new DefaultInterpolator(services.GetRequiredService<I18Next.Net.Logging.ILogger>())
                {
                    MissingValueHandler = (_, placeholder) => placeholder.Value
                })
                .UseDefaultLanguage(AppLanguages.Default)
                .UseDefaultNamespace(AppLanguages.DefaultNamespace)
                .UseFallbackLanguage(AppLanguages.Default);

            return builder;
        }

        /// <summary>
        /// Culture of a request: the URL prefix of the pages (<c>/fr/…</c>), else <c>?culture=</c> (SignalR hub), else
        /// <c>Accept-Language</c> (API calls of the browser), else English. No cookie: the choice lives in localStorage.
        /// Must come after <c>UseRouting</c> (the prefix is a route value).
        /// </summary>
        public static IApplicationBuilder UseAppLocalization(this IApplicationBuilder app)
        {
            string[] codes = AppLanguages.Codes.ToArray();
            app.UseRequestLocalization(options =>
            {
                options.SetDefaultCulture(AppLanguages.Default)
                    .AddSupportedCultures(codes)
                    .AddSupportedUICultures(codes);
                options.RequestCultureProviders =
                [
                    new RouteDataRequestCultureProvider { RouteDataStringKey = AppLanguages.RouteKey, UIRouteDataStringKey = AppLanguages.RouteKey, Options = options },
                    new QueryStringRequestCultureProvider { QueryStringKey = AppLanguages.RouteKey, UIQueryStringKey = AppLanguages.RouteKey, Options = options },
                    new AcceptLanguageHeaderRequestCultureProvider { Options = options },
                ];
            });

            return app;
        }
    }
}
