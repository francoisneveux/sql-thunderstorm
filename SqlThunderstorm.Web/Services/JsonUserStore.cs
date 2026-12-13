using Microsoft.AspNetCore.Identity;
using SqlThunderstorm.Web.Models.Account;
using SqlThunderstorm.Web.Models.Configuration;

namespace SqlThunderstorm.Web.Services
{
    /// <summary>
    /// Store of ASP.NET Core Identity's UserManager over the accounts of the configuration file
    /// (<see cref="SqlThunderstormConfiguration.Users"/>): Identity does the hashing, validation, security stamps and
    /// lockout; this class only reads and writes <see cref="UserConfiguration"/>. Every write goes through
    /// <see cref="ISqlThunderstormConfigurationStore.UpdateAsync"/> (one lock) and checks there, like Identity's EF store:
    /// the concurrency stamp (a write from a stale copy fails with <c>ConcurrencyFailure</c>), unique names, and the rule
    /// Identity does not know (<see cref="UserAccounts.CheckAdmins"/>: always an Admin), returned as an
    /// <see cref="IdentityError"/> whose code is the <see cref="UserAccountError"/> name.
    /// </summary>
    public sealed class JsonUserStore(
        ISqlThunderstormConfigurationStore configurationStore,
        ILookupNormalizer normalizer,
        IdentityErrorDescriber errorDescriber)
        : IUserPasswordStore<AppUser>, IUserSecurityStampStore<AppUser>, IUserLockoutStore<AppUser>
    {
        // ---------------------------------------------------------------- persistence

        public Task<IdentityResult> CreateAsync(AppUser user, CancellationToken cancellationToken)
        {
            return ChangeAsync(user, users => ([.. users, ToConfiguration(user, user.ConcurrencyStamp!)], null), cancellationToken);
        }

        public Task<IdentityResult> UpdateAsync(AppUser user, CancellationToken cancellationToken)
        {
            string newStamp = Guid.NewGuid().ToString();

            return ChangeAsync(user, users => WithStoredCopy(users, user) ?? (users.Select(u => u.Id == user.Id ? ToConfiguration(user, newStamp) : u).ToList(), null), cancellationToken, newStamp);
        }

        public Task<IdentityResult> DeleteAsync(AppUser user, CancellationToken cancellationToken)
        {
            return ChangeAsync(user, users => WithStoredCopy(users, user) ?? (users.Where(u => u.Id != user.Id).ToList(), null), cancellationToken);
        }

        public Task<AppUser?> FindByIdAsync(string userId, CancellationToken cancellationToken)
        {
            UserConfiguration? stored = UserAccounts.FindById(configurationStore.Current.Users, userId);

            return Task.FromResult(stored is null ? null : ToAppUser(stored));
        }

        public Task<AppUser?> FindByNameAsync(string normalizedUserName, CancellationToken cancellationToken)
        {
            UserConfiguration? stored = configurationStore.Current.Users
                .FirstOrDefault(u => Normalize(u.Username) == normalizedUserName);

            return Task.FromResult(stored is null ? null : ToAppUser(stored));
        }

        // ---------------------------------------------------------------- properties (on the working copy)

        public Task<string> GetUserIdAsync(AppUser user, CancellationToken cancellationToken) => Task.FromResult(user.Id);

        public Task<string?> GetUserNameAsync(AppUser user, CancellationToken cancellationToken) => Task.FromResult(user.UserName);

        public Task SetUserNameAsync(AppUser user, string? userName, CancellationToken cancellationToken)
        {
            user.UserName = userName;

            return Task.CompletedTask;
        }

        public Task<string?> GetNormalizedUserNameAsync(AppUser user, CancellationToken cancellationToken) => Task.FromResult(user.NormalizedUserName);

        public Task SetNormalizedUserNameAsync(AppUser user, string? normalizedName, CancellationToken cancellationToken)
        {
            user.NormalizedUserName = normalizedName;

            return Task.CompletedTask;
        }

        public Task SetPasswordHashAsync(AppUser user, string? passwordHash, CancellationToken cancellationToken)
        {
            user.PasswordHash = passwordHash;

            return Task.CompletedTask;
        }

        public Task<string?> GetPasswordHashAsync(AppUser user, CancellationToken cancellationToken) => Task.FromResult(user.PasswordHash);

        public Task<bool> HasPasswordAsync(AppUser user, CancellationToken cancellationToken) => Task.FromResult(user.PasswordHash is not null);

        public Task SetSecurityStampAsync(AppUser user, string stamp, CancellationToken cancellationToken)
        {
            user.SecurityStamp = stamp;

            return Task.CompletedTask;
        }

        public Task<string?> GetSecurityStampAsync(AppUser user, CancellationToken cancellationToken) => Task.FromResult(user.SecurityStamp);

        public Task<DateTimeOffset?> GetLockoutEndDateAsync(AppUser user, CancellationToken cancellationToken) => Task.FromResult(user.LockoutEnd);

        public Task SetLockoutEndDateAsync(AppUser user, DateTimeOffset? lockoutEnd, CancellationToken cancellationToken)
        {
            user.LockoutEnd = lockoutEnd;

            return Task.CompletedTask;
        }

        public Task<int> IncrementAccessFailedCountAsync(AppUser user, CancellationToken cancellationToken)
        {
            user.AccessFailedCount++;

            return Task.FromResult(user.AccessFailedCount);
        }

        public Task ResetAccessFailedCountAsync(AppUser user, CancellationToken cancellationToken)
        {
            user.AccessFailedCount = 0;

            return Task.CompletedTask;
        }

        public Task<int> GetAccessFailedCountAsync(AppUser user, CancellationToken cancellationToken) => Task.FromResult(user.AccessFailedCount);

        public Task<bool> GetLockoutEnabledAsync(AppUser user, CancellationToken cancellationToken) => Task.FromResult(user.LockoutEnabled);

        public Task SetLockoutEnabledAsync(AppUser user, bool enabled, CancellationToken cancellationToken)
        {
            user.LockoutEnabled = enabled;

            return Task.CompletedTask;
        }

        public void Dispose()
        {
        }

        // ---------------------------------------------------------------- helpers

        /// <summary>
        /// Applies <paramref name="change"/> to the stored accounts under the store lock, unless it returns an error, the
        /// names are no longer unique or no Admin would be left. A refused change saves nothing. On success the working
        /// copy gets <paramref name="newConcurrencyStamp"/> (the stamp now stored), so it can be saved again.
        /// </summary>
        private async Task<IdentityResult> ChangeAsync(
            AppUser user,
            Func<IReadOnlyList<UserConfiguration>, (IReadOnlyList<UserConfiguration>? Users, IdentityError? Error)> change,
            CancellationToken cancellationToken,
            string? newConcurrencyStamp = null)
        {
            IdentityError? error = null;

            await configurationStore.UpdateAsync(current =>
            {
                (IReadOnlyList<UserConfiguration>? users, IdentityError? changeError) = change(current.Users);
                UserAccountError? accountError = users is null ? null : UserAccounts.CheckAdmins(current.Users, users);
                bool duplicateName = users is not null && users.GroupBy(u => Normalize(u.Username)).Any(g => g.Count() > 1);
                error = changeError
                    ?? (duplicateName ? errorDescriber.DuplicateUserName(user.UserName ?? "") : null)
                    ?? (accountError is null ? null : new IdentityError { Code = accountError.Value.ToString(), Description = accountError.Value.ToString() });

                return error is null
                    ? new SqlThunderstormConfiguration { Groups = current.Groups, Users = [.. users!] }
                    : current;
            }, cancellationToken);

            if (error is null && newConcurrencyStamp is not null)
            {
                user.ConcurrencyStamp = newConcurrencyStamp;
            }

            return error is null ? IdentityResult.Success : IdentityResult.Failed(error);
        }

        /// <summary>An error when the stored account is gone or was saved since <paramref name="user"/> was read; else null.</summary>
        private (IReadOnlyList<UserConfiguration>? Users, IdentityError? Error)? WithStoredCopy(IReadOnlyList<UserConfiguration> users, AppUser user)
        {
            UserConfiguration? stored = UserAccounts.FindById(users, user.Id);
            IdentityError? error = stored is null
                ? new IdentityError { Code = nameof(UserAccountError.NotFound), Description = nameof(UserAccountError.NotFound) }
                : stored.ConcurrencyStamp != user.ConcurrencyStamp ? errorDescriber.ConcurrencyFailure()
                : null;

            return error is null ? null : (null, error);
        }

        private string Normalize(string name)
        {
            return normalizer.NormalizeName(name.Trim());
        }

        private AppUser ToAppUser(UserConfiguration stored)
        {
            return new AppUser
            {
                Id = stored.Id,
                UserName = stored.Username,
                NormalizedUserName = Normalize(stored.Username),
                PasswordHash = stored.PasswordHash,
                SecurityStamp = stored.SecurityStamp,
                ConcurrencyStamp = stored.ConcurrencyStamp,
                Role = stored.Role,
                AccessFailedCount = stored.AccessFailedCount,
                LockoutEnd = stored.LockoutEnd,
                LockoutEnabled = true
            };
        }

        private static UserConfiguration ToConfiguration(AppUser user, string concurrencyStamp)
        {
            return new UserConfiguration
            {
                Id = user.Id,
                Username = user.UserName!.Trim(),
                PasswordHash = user.PasswordHash ?? "",
                SecurityStamp = user.SecurityStamp ?? "",
                ConcurrencyStamp = concurrencyStamp,
                Role = user.Role,
                AccessFailedCount = user.AccessFailedCount,
                LockoutEnd = user.LockoutEnd
            };
        }
    }
}
