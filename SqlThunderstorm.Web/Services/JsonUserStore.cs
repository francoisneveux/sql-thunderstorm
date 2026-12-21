using Microsoft.AspNetCore.Identity;
using SqlThunderstorm.Web.Models.Account;
using SqlThunderstorm.Web.Models.Configuration;
using System.Buffers.Text;

namespace SqlThunderstorm.Web.Services
{
    /// <summary>
    /// Store of ASP.NET Core Identity's UserManager over the accounts of the configuration file
    /// (<see cref="SqlThunderstormConfiguration.Users"/>): Identity does the hashing, validation, security stamps and
    /// lockout; this class only reads and writes <see cref="UserConfiguration"/>. Every write goes through
    /// <see cref="ISqlThunderstormConfigurationStore.UpdateAsync"/> (one lock) and checks there, like Identity's EF store:
    /// the concurrency stamp (a write from a stale copy fails with <c>ConcurrencyFailure</c>), unique names, and the rule
    /// Identity does not know (<see cref="UserAccounts.CheckAdmins"/>: always an Admin), returned as an
    /// <see cref="IdentityError"/> whose code is the <see cref="UserAccountError"/> name. Passkeys are kept on the working
    /// copy (<see cref="AppUser.Passkeys"/>) and saved with it, like the hash: Identity's UserManager changes them, then saves.
    /// </summary>
    public sealed class JsonUserStore(
        ISqlThunderstormConfigurationStore configurationStore,
        ILookupNormalizer normalizer,
        IdentityErrorDescriber errorDescriber)
        : IUserPasswordStore<AppUser>, IUserSecurityStampStore<AppUser>, IUserLockoutStore<AppUser>, IUserPasskeyStore<AppUser>
    {
        // ---------------------------------------------------------------- persistence

        public Task<IdentityResult> CreateAsync(AppUser user, CancellationToken cancellationToken)
        {
            return SaveAsync(user, isNew: true, users => [.. users, ToConfiguration(user)], cancellationToken);
        }

        public async Task<IdentityResult> UpdateAsync(AppUser user, CancellationToken cancellationToken)
        {
            UserConfiguration saved = ToConfiguration(user) with { ConcurrencyStamp = Guid.NewGuid().ToString() };
            IdentityResult result = await SaveAsync(user, isNew: false, users => users.Select(u => u.Id == user.Id ? saved : u), cancellationToken);

            if (result.Succeeded)
            {
                // The working copy can be saved again
                user.ConcurrencyStamp = saved.ConcurrencyStamp;
            }

            return result;
        }

        public Task<IdentityResult> DeleteAsync(AppUser user, CancellationToken cancellationToken)
        {
            return SaveAsync(user, isNew: false, users => users.Where(u => u.Id != user.Id), cancellationToken);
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

        // ---------------------------------------------------------------- passkeys (on the working copy)

        public Task AddOrUpdatePasskeyAsync(AppUser user, UserPasskeyInfo passkey, CancellationToken cancellationToken)
        {
            int index = user.Passkeys.FindIndex(p => p.CredentialId.AsSpan().SequenceEqual(passkey.CredentialId));
            if (index < 0)
            {
                user.Passkeys.Add(passkey);
            }
            else
            {
                user.Passkeys[index] = passkey;
            }

            return Task.CompletedTask;
        }

        public Task<IList<UserPasskeyInfo>> GetPasskeysAsync(AppUser user, CancellationToken cancellationToken)
        {
            return Task.FromResult<IList<UserPasskeyInfo>>([.. user.Passkeys]);
        }

        public Task<AppUser?> FindByPasskeyIdAsync(byte[] credentialId, CancellationToken cancellationToken)
        {
            string id = Base64Url.EncodeToString(credentialId);
            UserConfiguration? stored = configurationStore.Current.Users
                .FirstOrDefault(u => u.Passkeys.Any(p => string.Equals(p.CredentialId, id, StringComparison.Ordinal)));

            return Task.FromResult(stored is null ? null : ToAppUser(stored));
        }

        public Task<UserPasskeyInfo?> FindPasskeyAsync(AppUser user, byte[] credentialId, CancellationToken cancellationToken)
        {
            return Task.FromResult(user.Passkeys.FirstOrDefault(p => p.CredentialId.AsSpan().SequenceEqual(credentialId)));
        }

        public Task RemovePasskeyAsync(AppUser user, byte[] credentialId, CancellationToken cancellationToken)
        {
            user.Passkeys.RemoveAll(p => p.CredentialId.AsSpan().SequenceEqual(credentialId));

            return Task.CompletedTask;
        }

        public void Dispose()
        {
        }

        // ---------------------------------------------------------------- helpers

        /// <summary>Applies <paramref name="change"/> to the stored accounts under the store lock; a refused change saves nothing.</summary>
        private async Task<IdentityResult> SaveAsync(
            AppUser user,
            bool isNew,
            Func<IReadOnlyList<UserConfiguration>, IEnumerable<UserConfiguration>> change,
            CancellationToken cancellationToken)
        {
            IdentityError? error = null;

            await configurationStore.UpdateAsync(current =>
            {
                UserConfiguration[] users = [.. change(current.Users)];
                error = FindError(user, isNew, current.Users, users);

                return error is null ? current with { Users = users } : current;
            }, cancellationToken);

            return error is null ? IdentityResult.Success : IdentityResult.Failed(error);
        }

        private IdentityError? FindError(AppUser user, bool isNew, IReadOnlyList<UserConfiguration> before, IReadOnlyList<UserConfiguration> after)
        {
            UserConfiguration? stored = UserAccounts.FindById(before, user.Id);
            UserAccountError? ruleError = !isNew && stored is null ? UserAccountError.NotFound : UserAccounts.CheckAdmins(before, after);
            IdentityError? error = null;

            if (stored is not null && stored.ConcurrencyStamp != user.ConcurrencyStamp)
            {
                error = errorDescriber.ConcurrencyFailure();
            }
            else if (after.GroupBy(u => Normalize(u.Username)).Any(g => g.Count() > 1))
            {
                error = errorDescriber.DuplicateUserName(user.UserName!);
            }
            else if (ruleError is not null)
            {
                error = new IdentityError { Code = ruleError.Value.ToString(), Description = ruleError.Value.ToString() };
            }

            return error;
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
                LockoutEnabled = true,
                Passkeys = [.. stored.Passkeys.Select(ToPasskeyInfo)]
            };
        }

        private static UserConfiguration ToConfiguration(AppUser user)
        {
            return new UserConfiguration
            {
                Id = user.Id,
                Username = user.UserName!.Trim(),
                PasswordHash = user.PasswordHash ?? "",
                SecurityStamp = user.SecurityStamp ?? "",
                ConcurrencyStamp = user.ConcurrencyStamp!,
                Role = user.Role,
                AccessFailedCount = user.AccessFailedCount,
                LockoutEnd = user.LockoutEnd,
                Passkeys = [.. user.Passkeys.Select(ToPasskeyConfiguration)]
            };
        }

        private static UserPasskeyInfo ToPasskeyInfo(PasskeyConfiguration stored)
        {
            return new UserPasskeyInfo(
                Base64Url.DecodeFromChars(stored.CredentialId),
                Base64Url.DecodeFromChars(stored.PublicKey),
                stored.CreatedAt,
                stored.SignCount,
                stored.Transports?.ToArray(),
                stored.IsUserVerified,
                stored.IsBackupEligible,
                stored.IsBackedUp,
                Base64Url.DecodeFromChars(stored.AttestationObject),
                Base64Url.DecodeFromChars(stored.ClientDataJson))
            {
                Name = stored.Name
            };
        }

        private static PasskeyConfiguration ToPasskeyConfiguration(UserPasskeyInfo passkey)
        {
            return new PasskeyConfiguration
            {
                CredentialId = Base64Url.EncodeToString(passkey.CredentialId),
                PublicKey = Base64Url.EncodeToString(passkey.PublicKey),
                Name = passkey.Name!, // always set by PasskeyService (Identity allows null)
                CreatedAt = passkey.CreatedAt,
                SignCount = passkey.SignCount,
                Transports = passkey.Transports,
                IsUserVerified = passkey.IsUserVerified,
                IsBackupEligible = passkey.IsBackupEligible,
                IsBackedUp = passkey.IsBackedUp,
                AttestationObject = Base64Url.EncodeToString(passkey.AttestationObject),
                ClientDataJson = Base64Url.EncodeToString(passkey.ClientDataJson)
            };
        }
    }
}
