namespace SqlThunderstorm.Web.Models.Configuration
{
    /// <summary>One account of <c>SqlThunderstorm:Auth:Users</c>.</summary>
    public class AuthUserOptions
    {
        public string? Username { get; set; }

        public string? Password { get; set; }

        /// <summary>Group of the account: <see cref="AuthRole.User"/> (no Settings) by default.</summary>
        public AuthRole Role { get; set; } = AuthRole.User;
    }
}
