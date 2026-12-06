namespace SqlThunderstorm.Web.Localization
{
    /// <summary>A language of the user interface, offered by the flag menu of the header.</summary>
    public class AppLanguage
    {
        /// <summary>Two-letter code: URL prefix (<c>/fr/History</c>), culture and folder of <c>locales/</c>.</summary>
        public required string Code { get; init; }

        /// <summary>Name in the language itself (English, Français).</summary>
        public required string NativeName { get; init; }

        /// <summary>Flag shown in the menu, under <c>wwwroot</c>.</summary>
        public required string FlagPath { get; init; }
    }
}
