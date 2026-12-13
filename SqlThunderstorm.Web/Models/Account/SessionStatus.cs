namespace SqlThunderstorm.Web.Models.Account
{
    /// <summary>State of a login cookie against the current accounts (<c>UserSession.Check</c>).</summary>
    public enum SessionStatus
    {
        /// <summary>Same account, same security stamp, same name and role.</summary>
        Valid,

        /// <summary>The account was deleted or its security stamp changed (new password): the session ends.</summary>
        Rejected,

        /// <summary>The account was renamed or its role changed in Settings: the cookie is reissued.</summary>
        Changed
    }
}
