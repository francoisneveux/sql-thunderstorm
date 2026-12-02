namespace SqlThunderstorm.Web.Models.Configuration
{
    /// <summary>
    /// Group of an account of <c>SqlThunderstorm:Auth</c>, stored as a role claim in the login cookie.
    /// </summary>
    public enum AuthRole
    {
        /// <summary>Everything, Settings included.</summary>
        Admin,

        /// <summary>Runs queries and uses the History, but has no access to Settings.</summary>
        User
    }
}
