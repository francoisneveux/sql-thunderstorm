using I18Next.Net;

namespace SqlThunderstorm.Web.Localization
{
    /// <summary>
    /// Typed translations generated at build time by I18Next.Net.Generators from <c>locales/en/*.json</c>: one file
    /// (namespace) per page plus <c>common</c> and <c>results</c>. English is the source; every other language must
    /// have the same keys and placeholders, or the build fails.
    /// Use <c>await i18n.Home().ExecuteAsync()</c> (async and sync method per key, a parameter per placeholder, <c>count</c> for a plural),
    /// <c>await i18n.Home().Client.ToObjectAsync()</c> for the texts of the page's JavaScript, and
    /// <c>Translations.Keys.Settings.Validation.HostRequired</c> where a constant is needed (validation attributes).
    /// </summary>
    [I18NextResources("locales", SourceLanguage = AppLanguages.Default, DefaultNamespace = AppLanguages.DefaultNamespace)]
    public static partial class Translations;
}
