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
            LoginStatus status = LoginStatus.Failed;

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

            string? userId = assertion is { Succeeded: true } ? assertion.User.Id : null;

            if (userId is not null)
            {
                SemaphoreSlim gate = AccountGates.GetOrAdd(userId, _ => new SemaphoreSlim(1, 1));
                await gate.WaitAsync();
                try
                {
                    AppUser? current = await userManager.FindByIdAsync(userId);
                    if (current is not null && await userManager.IsLockedOutAsync(current))
                    {
                        status = LoginStatus.LockedOut;
                    }
                    else if (current is not null)
                    {
                        // Saves the signature counter and backup state of this sign-in (a replayed assertion then fails)
                        IdentityResult saved = await userManager.AddOrUpdatePasskeyAsync(current, assertion!.Passkey!);
                        status = saved.Succeeded ? LoginStatus.Succeeded : LoginStatus.Failed;
                    }
                }
                finally
                {
                    gate.Release();
                }
            }

            return new LoginResult
            {
                Status = status,
                User = status == LoginStatus.Succeeded ? UserAccounts.FindById(configurationStore.Current.Users, userId) : null
            };
        }

        public async Task<LoginResult> ValidateAsync(string username, string password)
        {
            AppUser? user = await userManager.FindByNameAsync(username.Trim());
            LoginStatus status = LoginStatus.Failed;

            if (user is null)
            {
                userManager.PasswordHasher.VerifyHashedPassword(DummyUser, DummyHash, password);
            }
            else
            {
                SemaphoreSlim gate = AccountGates.GetOrAdd(user.Id, _ => new SemaphoreSlim(1, 1));
                await gate.WaitAsync();
                try
                {
                    // Re-read inside the gate: the previous check of this account may have just saved it
                    AppUser? current = await userManager.FindByIdAsync(user.Id);
                    SignInResult result = current is null
                        ? SignInResult.Failed
                        : await signInManager.CheckPasswordSignInAsync(current, password, lockoutOnFailure: true);
                    status = result.Succeeded ? LoginStatus.Succeeded
                        : result.IsLockedOut ? LoginStatus.LockedOut
                        : LoginStatus.Failed;
                }
                finally
                {
                    gate.Release();
                }
            }

            return new LoginResult
            {
                Status = status,
                User = status == LoginStatus.Succeeded ? UserAccounts.FindById(configurationStore.Current.Users, user!.Id) : null
            };
        }
    }
}
