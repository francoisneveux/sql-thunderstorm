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
    /// </summary>
    public class LoginValidator(
        UserManager<AppUser> userManager,
        SignInManager<AppUser> signInManager,
        ISqlThunderstormConfigurationStore configurationStore)
    {
        private static readonly AppUser DummyUser = new();
        private static readonly string DummyHash = new PasswordHasher<AppUser>().HashPassword(DummyUser, Guid.NewGuid().ToString());

        /// <summary>One gate per account id (bounded by the number of accounts: unknown names never get one).</summary>
        private static readonly ConcurrentDictionary<string, SemaphoreSlim> AccountGates = new();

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
