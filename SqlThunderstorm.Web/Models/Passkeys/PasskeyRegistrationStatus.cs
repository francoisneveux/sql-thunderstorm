namespace SqlThunderstorm.Web.Models.Passkeys
{
    public enum PasskeyRegistrationStatus
    {
        Added,

        /// <summary>
        /// Identity refused the credential (challenge expired or already used, wrong origin, credential already
        /// registered, signature...) or it was created for another account.
        /// </summary>
        Rejected,

        /// <summary>The credential is valid but the account could not be saved (deleted or changed meanwhile).</summary>
        NotSaved
    }
}
