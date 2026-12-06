using I18Next.Net;
using SqlThunderstorm.Web.Localization;

namespace SqlThunderstorm.Web.Test
{
    /// <summary>
    /// Translations: the keys themselves are checked at build time (I18Next.Net.Generators); these tests cover the
    /// runtime parts: language switch URL, plurals and the French files.
    /// </summary>
    public class LocalizationTests
    {
        [Theory]
        [InlineData("/", "", "fr", "/fr")]
        [InlineData("/en", "", "fr", "/fr")]
        [InlineData("/en/History", "?q=billing", "fr", "/fr/History?q=billing")]
        [InlineData("/fr/Settings/Index", "", "en", "/en/Settings/Index")]
        [InlineData("/History", "", "en", "/en/History")]
        [InlineData("/english/page", "", "fr", "/fr/english/page")]
        public void SwitchUrl_ReplacesOrAddsTheLanguagePrefix(string path, string query, string code, string expected)
        {
            string url = AppLanguages.SwitchUrl(path, query, code);

            Assert.Equal(expected, url);
        }


        [Fact]
        public void Translation_PluralsAndPlaceholders()
        {
            II18Next i18N = TestTranslations.English;

            Assert.Equal("1 row affected", i18N.Results().RowsAffected(1));
            Assert.Equal("3 rows affected", i18N.Results().RowsAffected(3));
            Assert.Equal("Group 'Billing' saved.", i18N.Settings().GroupSaved(name: "Billing"));
        }

        [Fact]
        public void Translation_French()
        {
            II18Next i18N = TestTranslations.English;

            Assert.Equal("Exécuter", i18N.Home().Execute(language: "fr"));
            // French: 0 and 1 are singular
            Assert.Equal("0 ligne affectée", i18N.Results().RowsAffected(0, language: "fr"));
            Assert.Equal("2 lignes affectées", i18N.Results().RowsAffected(2, language: "fr"));
            // CLDR "many" (round millions): its own _many key, else the translation would fall back to English
            Assert.Equal("1000000 de lignes affectées", i18N.Results().RowsAffected(1_000_000, language: "fr"));
            Assert.Equal("1500 lignes affectées", i18N.Results().RowsAffected(1500, language: "fr"));
        }
    }
}
