namespace SqlThunderstorm.Web.Models.Account
{
    /// <summary>Bounds of the passkey inputs posted by the browser.</summary>
    public static class PasskeyLimits
    {
        /// <summary>
        /// JSON of a <c>PublicKeyCredential</c>: a few KB for an assertion; a registration also carries the attestation
        /// object (certificates of a hardware key).
        /// </summary>
        public const int CredentialJsonLength = 65536;

        /// <summary>Name the user gives to a passkey.</summary>
        public const int NameLength = 64;
    }
}
