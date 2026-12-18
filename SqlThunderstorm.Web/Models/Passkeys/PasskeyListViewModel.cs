namespace SqlThunderstorm.Web.Models.Passkeys
{
    /// <summary>
    /// The passkey list (partial <c>_PasskeyList</c>): on the Passkeys page (own account) and in Settings &gt; Users
    /// (an admin removing a lost device). Each row posts its credential id to <see cref="DeleteController"/>.<see cref="DeleteAction"/>.
    /// </summary>
    public sealed record PasskeyListViewModel
    {
        public required IReadOnlyList<PasskeySummary> Passkeys { get; init; }

        public required string DeleteController { get; init; }

        public required string DeleteAction { get; init; }

        /// <summary>Account the passkeys belong to, posted as <c>user</c> (Settings &gt; Users); null = the signed-in account.</summary>
        public required string? UserName { get; init; }
    }
}
