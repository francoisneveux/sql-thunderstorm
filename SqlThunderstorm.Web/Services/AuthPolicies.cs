namespace SqlThunderstorm.Web.Services
{
    /// <summary>Authorization policy names (registered in Program.cs).</summary>
    public static class AuthPolicies
    {
        /// <summary>
        /// Settings pages (environments and users): the Admin group once Settings &gt; Users holds an account, everyone while there is none.
        /// Views check it with <c>IAuthorizationService</c> to show or hide the Settings links.
        /// </summary>
        public const string Settings = "Settings";
    }
}
