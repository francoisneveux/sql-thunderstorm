namespace SqlThunderstorm.Web.Models.Configuration
{
    /// <summary>
    /// Bound from <c>SqlThunderstorm:Auth</c> (appsettings.json, or environment variables such as
    /// <c>SqlThunderstorm__Auth__Enabled</c>). Disabled by default: no login, everything is accessible.
    /// When enabled, at least one account (<see cref="Username"/>/<see cref="Password"/> and/or
    /// <see cref="Users"/>) is required, otherwise the application refuses to start.
    /// </summary>
    public class AuthOptions
    {
        public const string SectionName = "SqlThunderstorm:Auth";

        /// <summary>Turns the cookie login on. False (default) = the application is open, as before.</summary>
        public bool Enabled { get; set; }

        /// <summary>Single account, the simplest to set from docker compose.</summary>
        public string? Username { get; set; }

        /// <summary>Password of <see cref="Username"/> (plain text: pass it as a secret or an environment variable).</summary>
        public string? Password { get; set; }

        /// <summary>Group of <see cref="Username"/>: <see cref="AuthRole.Admin"/> by default (the main account).</summary>
        public AuthRole Role { get; set; } = AuthRole.Admin;

        /// <summary>Additional accounts (<c>SqlThunderstorm__Auth__Users__0__Username</c>…), <see cref="AuthRole.User"/> unless their Role says otherwise.</summary>
        public AuthUserOptions[] Users { get; set; } = [];

        /// <summary>How long a login lasts without activity (sliding), in hours.</summary>
        public int SessionHours { get; set; } = 12;
    }
}
