namespace SqlThunderstorm.Web.Models.Account
{
    /// <summary>
    /// Rules of the application on top of Identity's (checked by <c>JsonUserStore</c> when saving): its name is the
    /// <c>IdentityError.Code</c> returned.
    /// </summary>
    public enum UserAccountError
    {
        /// <summary>The first account turns the login on: it must be able to open Settings.</summary>
        FirstMustBeAdmin,

        /// <summary>Deleting or demoting it would leave no account able to open Settings.</summary>
        LastAdmin,

        /// <summary>The edited or deleted account no longer exists.</summary>
        NotFound
    }
}
