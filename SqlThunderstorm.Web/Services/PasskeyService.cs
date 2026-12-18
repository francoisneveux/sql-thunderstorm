using Microsoft.AspNetCore.Identity;
using SqlThunderstorm.Web.Models.Account;
using SqlThunderstorm.Web.Models.Configuration;
using SqlThunderstorm.Web.Models.Passkeys;
using System.Buffers.Text;
using System.Globalization;

namespace SqlThunderstorm.Web.Services
{
    /// <summary>
    /// Passkeys of an account through ASP.NET Core Identity: <see cref="SignInManager{TUser}"/> makes the options of
    /// <c>navigator.credentials.create()</c> and verifies the credential the browser returns (challenge, origin, key);
    /// <see cref="UserManager{TUser}"/> saves it on the account (<see cref="JsonUserStore"/>). Removing a passkey renews
    /// the security stamp: the sessions it opened end.
    /// </summary>
    public class PasskeyService(
        UserManager<AppUser> userManager,
        SignInManager<AppUser> signInManager,
        ILogger<PasskeyService> logger)
    {
        public Task<string> MakeCreationOptionsAsync(UserConfiguration user)
        {
            return signInManager.MakePasskeyCreationOptionsAsync(new PasskeyUserEntity
            {
                Id = user.Id,
                Name = user.Username,
                DisplayName = user.Username
            });
        }

        /// <param name="userId"></param>
        /// <param name="credentialJson">The JSON of the credential returned by <c>navigator.credentials.create()</c>.</param>
        /// <param name="name"></param>
        public async Task<PasskeyRegistrationStatus> RegisterAsync(string userId, string credentialJson, string? name)
        {
            PasskeyAttestationResult? attestation = null;
            PasskeyRegistrationStatus status = PasskeyRegistrationStatus.Rejected;

            try
            {
                attestation = await signInManager.PerformPasskeyAttestationAsync(credentialJson);
            }
            catch (InvalidOperationException exception)
            {
                // No ceremony state: the options cookie expired (5 minutes) or was already used
                logger.LogWarning("Passkey registration without a pending challenge: {Error}", exception.Message);
            }

            if (attestation is { Succeeded: false })
            {
                logger.LogWarning("Passkey registration refused: {Error}", attestation.Failure.Message);
            }
            else if (attestation is { Succeeded: true } && attestation.UserEntity.Id != userId)
            {
                logger.LogWarning("Passkey registration for another account refused");
            }
            else if (attestation is { Succeeded: true })
            {
                AppUser? user = await userManager.FindByIdAsync(userId);
                attestation.Passkey.Name = string.IsNullOrWhiteSpace(name) ? null : name.Trim();
                IdentityResult saved = user is null
                    ? IdentityResult.Failed(new IdentityError { Code = nameof(UserAccountError.NotFound), Description = "" })
                    : await userManager.AddOrUpdatePasskeyAsync(user, attestation.Passkey);
                status = saved.Succeeded ? PasskeyRegistrationStatus.Added : PasskeyRegistrationStatus.NotSaved;
            }

            return status;
        }

        /// <summary>Removes the passkey and renews the security stamp, so every session of the account ends.</summary>
        /// <returns>False when the account or the passkey no longer exists, or the account could not be saved.</returns>
        public async Task<bool> RemoveAsync(string userId, string credentialId)
        {
            AppUser? user = await userManager.FindByIdAsync(userId);
            byte[]? id = DecodeId(credentialId);
            bool removed = user is not null && id is not null && await userManager.GetPasskeyAsync(user, id) is not null;

            if (removed)
            {
                removed = (await userManager.RemovePasskeyAsync(user!, id!)).Succeeded
                    && (await userManager.UpdateSecurityStampAsync(user!)).Succeeded;
            }

            return removed;
        }

        public static IReadOnlyList<PasskeySummary> Summaries(IEnumerable<PasskeyConfiguration> passkeys, TimeZoneInfo timeZone)
        {
            return passkeys
                .OrderBy(p => p.CreatedAt)
                .Select(p => new PasskeySummary
                {
                    Id = p.CredentialId,
                    Name = p.Name,
                    CreatedAt = TimeZoneInfo.ConvertTime(p.CreatedAt, timeZone).ToString("g", CultureInfo.CurrentCulture),
                    IsSynced = p.IsBackedUp
                })
                .ToList();
        }

        private static byte[]? DecodeId(string credentialId)
        {
            byte[]? result = null;

            if (credentialId.Length is > 0 and <= 1024 && Base64Url.IsValid(credentialId))
            {
                result = Base64Url.DecodeFromChars(credentialId);
            }

            return result;
        }
    }
}
