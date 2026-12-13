using SqlThunderstorm.Web.Models.Configuration;

namespace SqlThunderstorm.Web.Models.Account
{
    public sealed record SessionCheck
    {
        public required SessionStatus Status { get; init; }

        /// <summary>The current account of the session; null when <see cref="Status"/> is <see cref="SessionStatus.Rejected"/>.</summary>
        public required UserConfiguration? User { get; init; }
    }
}
