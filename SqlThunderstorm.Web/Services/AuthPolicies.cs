namespace SqlThunderstorm.Web.Services
{
    /// <summary>Authorization policy names (registered in Program.cs).</summary>
    public static class AuthPolicies
    {
        /// <summary>
        /// Settings page: the Admin group only when the authentication is on, everyone when it is off.
        /// Views check it with <c>IAuthorizationService</c> to show or hide the Settings links.
        /// </summary>
        public const string Settings = "Settings";
    }
}
