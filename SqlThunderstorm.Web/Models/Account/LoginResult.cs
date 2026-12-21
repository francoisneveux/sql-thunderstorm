using SqlThunderstorm.Web.Models.Configuration;

namespace SqlThunderstorm.Web.Models.Account
{
    public sealed record LoginResult
    {
        public required LoginStatus Status { get; init; }

        /// <summary>The account signed in; null unless <see cref="Status"/> is <see cref="LoginStatus.Succeeded"/>.</summary>
        public required UserConfiguration? User { get; init; }
    }
}
