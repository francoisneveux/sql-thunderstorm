using Microsoft.AspNetCore.Identity;
using SqlThunderstorm.Web.Models.Account;
using System.Collections.Concurrent;

namespace SqlThunderstorm.Web.Services
{
    /// <summary>
    /// Sign-in check of the login page through ASP.NET Core Identity: <see cref="SignInManager{TUser}.CheckPasswordSignInAsync"/>
    /// verifies the password, rehashes an older hash and counts the failures (lockout). The checks of one account run
    /// one at a time, each on a fresh copy: parallel wrong passwords cannot all read the same failure count and escape
    /// the lockout. An unknown name is verified against a dummy hash (no hash to verify otherwise).
    /// A passkey sign-in is verified by Identity too (<see cref="SignInManager{TUser}.PerformPasskeyAssertionAsync"/>:
    /// challenge, origin, signature, counter); a locked-out account stays locked, and the new signature counter is saved.
    /// </summary>
    public class LoginValidator(
        UserManager<AppUser> userManager,
        SignInManager<AppUser> signInManager,
        ISqlThunderstormConfigurationStore configurationStore,
        ILogger<LoginValidator> logger)
    {
        private static readonly LoginResult Failed = new() { Status = LoginStatus.Failed, User = null };
        private static readonly AppUser DummyUser = new();
        private static readonly string DummyHash = new PasswordHasher<AppUser>().HashPassword(DummyUser, Guid.NewGuid().ToString());

        /// <summary>One gate per account id (bounded by the number of accounts: unknown names never get one).</summary>
        private static readonly ConcurrentDictionary<string, SemaphoreSlim> AccountGates = new();

        /// <summary>
        /// Options of <c>navigator.credentials.get()</c> for the login page (no user: the browser offers every passkey
        /// of the site). The challenge is kept in the passkey state cookie until <see cref="ValidatePasskeyAsync"/>.
        /// </summary>
        public Task<string> MakePasskeyRequestOptionsAsync()
        {
            return signInManager.MakePasskeyRequestOptionsAsync(null);
        }

        /// <param name="credentialJson">The JSON of the credential returned by <c>navigator.credentials.get()</c>.</param>
        public async Task<LoginResult> ValidatePasskeyAsync(string credentialJson)
        {
            PasskeyAssertionResult<AppUser>? assertion = null;
            LoginResult result = Failed;

            try
            {
                assertion = await signInManager.PerformPasskeyAssertionAsync(credentialJson);
            }
            catch (InvalidOperationException exception)
            {
                // No ceremony state: the options cookie expired (5 minutes) or was already used
                logger.LogWarning("Passkey sign-in without a pending challenge: {Error}", exception.Message);
            }

            if (assertion is { Succeeded: false })
            {
                logger.LogWarning("Passkey sign-in refused: {Error}", assertion.Failure.Message);
            }
            else if (assertion is { Succeeded: true })
            {
                result = await CheckAccountAsync(assertion.User.Id, user => CheckPasskeyAsync(user, assertion.Passkey));
            }

            return result;
        }

        public async Task<LoginResult> ValidateAsync(string username, string password)
        {
            AppUser? user = await userManager.FindByNameAsync(username.Trim());
            LoginResult result = Failed;

            if (user is null)
            {
                userManager.PasswordHasher.VerifyHashedPassword(DummyUser, DummyHash, password);
            }
            else
            {
                result = await CheckAccountAsync(user.Id, current => CheckPasswordAsync(current, password));
            }

            return result;
        }

        private async Task<LoginStatus> CheckPasswordAsync(AppUser user, string password)
        {
            SignInResult result = await signInManager.CheckPasswordSignInAsync(user, password, lockoutOnFailure: true);

            return result.Succeeded ? LoginStatus.Succeeded
                : result.IsLockedOut ? LoginStatus.LockedOut
                : LoginStatus.Failed;
        }

        private async Task<LoginStatus> CheckPasskeyAsync(AppUser user, UserPasskeyInfo passkey)
        {
            LoginStatus status = LoginStatus.LockedOut;

            if (!await userManager.IsLockedOutAsync(user))
            {
                // Saves the signature counter and backup state of this sign-in (a replayed assertion then fails)
                IdentityResult saved = await userManager.AddOrUpdatePasskeyAsync(user, passkey);
                status = saved.Succeeded ? LoginStatus.Succeeded : LoginStatus.Failed;
            }

            return status;
        }

        /// <summary>Runs <paramref name="check"/> alone for this account, on a copy read after the previous check saved it.</summary>
        private async Task<LoginResult> CheckAccountAsync(string userId, Func<AppUser, Task<LoginStatus>> check)
        {
            SemaphoreSlim gate = AccountGates.GetOrAdd(userId, _ => new SemaphoreSlim(1, 1));
            LoginStatus status;

            await gate.WaitAsync();
            try
            {
                AppUser? user = await userManager.FindByIdAsync(userId);
                status = user is null ? LoginStatus.Failed : await check(user);
            }
            finally
            {
                gate.Release();
            }

            return new LoginResult
            {
                Status = status,
                User = status == LoginStatus.Succeeded ? UserAccounts.FindById(configurationStore.Current.Users, userId) : null
            };
        }
    }
}
