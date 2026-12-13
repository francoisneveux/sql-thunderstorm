namespace SqlThunderstorm.Web.Models.Account
{
    public enum LoginStatus
    {
        Succeeded,

        /// <summary>Unknown name or wrong password.</summary>
        Failed,

        /// <summary>Too many failed sign-ins: locked for a while, even with the right password.</summary>
        LockedOut
    }
}
