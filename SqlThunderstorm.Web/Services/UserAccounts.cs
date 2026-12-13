using SqlThunderstorm.Web.Models.Account;
using SqlThunderstorm.Web.Models.Configuration;

namespace SqlThunderstorm.Web.Services
{
    /// <summary>
    /// Lookups in the stored accounts and the rule Identity does not know: as soon as there is an account, at least one
    /// is an Admin (so the first account is an Admin, and the last Admin can be neither deleted nor demoted).
    /// </summary>
    public static class UserAccounts
    {
        /// <summary>The account named <paramref name="name"/> (trimmed, case-insensitive), or null.</summary>
        public static UserConfiguration? Find(IReadOnlyList<UserConfiguration> users, string? name)
        {
            return name is null
                ? null
                : users.FirstOrDefault(u => string.Equals(u.Username.Trim(), name.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        public static UserConfiguration? FindById(IReadOnlyList<UserConfiguration> users, string? id)
        {
            return id is null ? null : users.FirstOrDefault(u => string.Equals(u.Id, id, StringComparison.Ordinal));
        }

        /// <summary>Why going from <paramref name="before"/> to <paramref name="after"/> is refused, or null.</summary>
        public static UserAccountError? CheckAdmins(IReadOnlyList<UserConfiguration> before, IReadOnlyList<UserConfiguration> after)
        {
            bool adminMissing = after.Count > 0 && after.All(u => u.Role != AuthRole.Admin);
            UserAccountError? error = !adminMissing ? null
                : before.Count == 0 ? UserAccountError.FirstMustBeAdmin
                : UserAccountError.LastAdmin;

            return error;
        }
    }
}
