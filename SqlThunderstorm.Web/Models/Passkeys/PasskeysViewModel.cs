namespace SqlThunderstorm.Web.Models.Passkeys
{
    /// <summary>The Passkeys page: the passkeys of the signed-in account.</summary>
    public sealed record PasskeysViewModel
    {
        public required string UserName { get; init; }

        public required IReadOnlyList<PasskeySummary> Passkeys { get; init; }
    }
}
