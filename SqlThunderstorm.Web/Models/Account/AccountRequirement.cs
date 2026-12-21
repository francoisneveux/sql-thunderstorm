using Microsoft.AspNetCore.Authorization;

namespace SqlThunderstorm.Web.Models.Account
{
    /// <summary>
    /// Access rule that follows the accounts of Settings &gt; Users, read on every request: with no account the
    /// application is public; with accounts, a signed-in user is required (an Admin when <see cref="AdminOnly"/>).
    /// </summary>
    public sealed class AccountRequirement : IAuthorizationRequirement
    {
        public required bool AdminOnly { get; init; }
    }
}
