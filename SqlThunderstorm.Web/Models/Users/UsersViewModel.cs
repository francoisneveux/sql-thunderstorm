using SqlThunderstorm.Web.Models.Passkeys;

namespace SqlThunderstorm.Web.Models.Users
{
    public sealed record UsersViewModel
    {
        public required IReadOnlyList<UserSummary> Users { get; init; }

        /// <summary>Account open in the editor (or a new one), if any.</summary>
        public required UserEditForm? Editor { get; init; }

        /// <summary>The account in the editor is locked (saving it unlocks it).</summary>
        public required bool EditorLockedOut { get; init; }

        /// <summary>Passkeys of the account in the editor (empty for a new one): an admin can remove them.</summary>
        public required IReadOnlyList<PasskeySummary> EditorPasskeys { get; init; }

        /// <summary>Minimum password length of the policy, for the hint.</summary>
        public required int PasswordMinLength { get; init; }

        /// <summary>The policy also requires character classes (digit, lower/upper case, symbol): no passphrase hint.</summary>
        public required bool PasswordComplexity { get; init; }

        public required string ConfigFilePath { get; init; }
    }
}
