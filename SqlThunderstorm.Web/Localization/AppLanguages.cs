using System.Globalization;
using System.Text.RegularExpressions;

namespace SqlThunderstorm.Web.Localization
{
    /// <summary>
    /// Languages of the user interface. The choice is kept in the browser (localStorage <c>sqlthunderstorm.lang</c>,
    /// no cookie) and reaches the server as the first segment of the URL (<c>/fr/History</c>): the <c>_Layout</c> head
    /// script redirects a page whose prefix differs from the saved choice (or, with none, from the browser language).
    /// Requests without a prefix (API, hub) carry it as <c>Accept-Language</c> or <c>?culture=</c>.
    /// </summary>
    public static class AppLanguages
    {
        public const string Default = "en";

        /// <summary>Namespace (file <c>locales/&lt;code&gt;/common.json</c>) of the texts shared by every page.</summary>
        public const string DefaultNamespace = "common";

        /// <summary>Route value holding the language (<c>{culture}/{controller}/{action}</c>).</summary>
        public const string RouteKey = "culture";

        public static readonly IReadOnlyList<AppLanguage> All =
        [
            new AppLanguage { Code = "en", NativeName = "English", FlagPath = "~/img/flags/en.svg" },
            new AppLanguage { Code = "fr", NativeName = "Français", FlagPath = "~/img/flags/fr.svg" },
        ];

        public static IReadOnlyList<string> Codes { get; } = All.Select(language => language.Code).ToList();

        /// <summary>Route constraint accepting only the supported codes.</summary>
        public static string RouteConstraint { get; } = $"^({string.Join('|', Codes)})$";

        /// <summary>Language of the current request (set by the request localization middleware).</summary>
        public static AppLanguage Current
        {
            get
            {
                string code = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
                AppLanguage language = All.FirstOrDefault(l => l.Code == code) ?? All[0];

                return language;
            }
        }

        /// <summary>
        /// Same page in another language: the language prefix of <paramref name="path"/> (if any) is replaced by
        /// <paramref name="code"/>, the query string is kept.
        /// </summary>
        public static string SwitchUrl(string path, string query, string code)
        {
            Match prefix = Prefix.Match(path);
            string rest = prefix.Success ? path[prefix.Length..] : path;
            string page = rest is "" or "/" ? "" : rest;
            string url = $"/{code}{page}{query}";

            return url;
        }

        private static readonly Regex Prefix = new($"^/({string.Join('|', Codes)})(?=/|$)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    }
}
