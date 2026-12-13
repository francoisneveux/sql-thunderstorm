using SqlThunderstorm.Web.Models.Configuration;

namespace SqlThunderstorm.Web.Models.Users
{
    /// <summary>One account of the Users sidebar.</summary>
    public sealed record UserSummary
    {
        public required string Name { get; init; }

        public required AuthRole Role { get; init; }

        /// <summary>The account of the signed-in user.</summary>
        public required bool IsCurrent { get; init; }

        /// <summary>Locked after too many failed sign-ins (Identity lockout).</summary>
        public required bool IsLockedOut { get; init; }
    }
}
