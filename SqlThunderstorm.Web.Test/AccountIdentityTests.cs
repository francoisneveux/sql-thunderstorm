using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using SqlThunderstorm.Web.Models.Account;
using SqlThunderstorm.Web.Models.Configuration;
using SqlThunderstorm.Web.Services;

namespace SqlThunderstorm.Web.Test
{
    /// <summary>
    /// Accounts through ASP.NET Core Identity's UserManager over <see cref="JsonUserStore"/>: password policy (NIST: 12
    /// characters, 4 distinct, no composition rule), unique names, the first account is an Admin, the last Admin stays,
    /// lockout after 5 failed sign-ins.
    /// </summary>
    public class AccountIdentityTests
    {
        private const string GoodPassword = "correct horse battery";

        private static async Task<AppUser> CreateAsync(IdentityTestHost host, string name, AuthRole role, string password = GoodPassword)
        {
            AppUser user = new() { UserName = name, Role = role };
            IdentityResult result = await host.Users.CreateAsync(user, password);
            Assert.True(result.Succeeded, string.Join(", ", result.Errors.Select(e => e.Code)));

            return user;
        }

        private static string ErrorCode(IdentityResult result)
        {
            return Assert.Single(result.Errors).Code;
        }

        [Fact]
        public async Task Create_FirstAccountAsUser_IsRefused()
        {
            using IdentityTestHost host = new();

            IdentityResult result = await host.Users.CreateAsync(new AppUser { UserName = "bob", Role = AuthRole.User }, GoodPassword);

            Assert.Equal(nameof(UserAccountError.FirstMustBeAdmin), ErrorCode(result));
            Assert.Empty(host.Store.Current.Users);
        }

        [Fact]
        public async Task Create_FirstAdmin_IsStoredHashedWithIdAndStamp()
        {
            using IdentityTestHost host = new();

            await CreateAsync(host, "admin", AuthRole.Admin);

            UserConfiguration stored = Assert.Single(host.Store.Current.Users);
            Assert.Equal("admin", stored.Username);
            Assert.Equal(AuthRole.Admin, stored.Role);
            Assert.False(string.IsNullOrEmpty(stored.Id));
            Assert.False(string.IsNullOrEmpty(stored.SecurityStamp));
            Assert.DoesNotContain(GoodPassword, stored.PasswordHash);
            AppUser reloaded = (await host.Users.FindByNameAsync("ADMIN"))!;
            Assert.True(await host.Users.CheckPasswordAsync(reloaded, GoodPassword));
        }

        [Fact]
        public async Task Create_SameNameOtherCase_IsDuplicate()
        {
            using IdentityTestHost host = new();
            await CreateAsync(host, "admin", AuthRole.Admin);

            IdentityResult result = await host.Users.CreateAsync(new AppUser { UserName = "Admin", Role = AuthRole.User }, GoodPassword);

            Assert.Equal("DuplicateUserName", ErrorCode(result));
        }

        [Theory]
        [InlineData("short pwd", "PasswordTooShort")]
        [InlineData("aaaaaaaaaaaa", "PasswordRequiresUniqueChars")]
        [InlineData("            ", "PasswordRequiresUniqueChars")]
        public async Task Create_WeakPassword_IsRefusedByThePolicy(string password, string code)
        {
            using IdentityTestHost host = new();

            IdentityResult result = await host.Users.CreateAsync(new AppUser { UserName = "admin", Role = AuthRole.Admin }, password);

            Assert.Contains(code, result.Errors.Select(e => e.Code));
        }

        [Fact]
        public async Task Create_PassphraseWithoutDigitOrSymbol_IsAccepted()
        {
            using IdentityTestHost host = new();

            IdentityResult result = await host.Users.CreateAsync(new AppUser { UserName = "admin", Role = AuthRole.Admin }, "correct horse");

            Assert.True(result.Succeeded);
        }

        [Fact]
        public async Task Update_DemoteTheLastAdmin_IsRefusedEvenWithOtherUsers()
        {
            using IdentityTestHost host = new();
            AppUser admin = await CreateAsync(host, "admin", AuthRole.Admin);
            await CreateAsync(host, "bob", AuthRole.User);

            admin.Role = AuthRole.User;
            IdentityResult result = await host.Users.UpdateAsync(admin);

            Assert.Equal(nameof(UserAccountError.LastAdmin), ErrorCode(result));
            Assert.Equal(AuthRole.Admin, UserAccounts.FindById(host.Store.Current.Users, admin.Id)!.Role);
        }

        [Fact]
        public async Task Update_RenameAndPromote_KeepsHashAndStamp()
        {
            using IdentityTestHost host = new();
            await CreateAsync(host, "admin", AuthRole.Admin);
            AppUser bob = await CreateAsync(host, "bob", AuthRole.User);
            UserConfiguration before = UserAccounts.FindById(host.Store.Current.Users, bob.Id)!;

            bob.UserName = "robert";
            bob.Role = AuthRole.Admin;
            Assert.True((await host.Users.UpdateAsync(bob)).Succeeded);

            UserConfiguration after = UserAccounts.FindById(host.Store.Current.Users, bob.Id)!;
            Assert.Equal("robert", after.Username);
            Assert.Equal(AuthRole.Admin, after.Role);
            Assert.Equal(before.PasswordHash, after.PasswordHash);
            Assert.Equal(before.SecurityStamp, after.SecurityStamp);
            Assert.Equal(new[] { "admin", "robert" }, host.Store.Current.Users.Select(u => u.Username));
        }

        [Fact]
        public async Task Delete_TheLastAdmin_IsRefused_AUser_IsRemoved()
        {
            using IdentityTestHost host = new();
            AppUser admin = await CreateAsync(host, "admin", AuthRole.Admin);
            AppUser bob = await CreateAsync(host, "bob", AuthRole.User);

            Assert.Equal(nameof(UserAccountError.LastAdmin), ErrorCode(await host.Users.DeleteAsync(admin)));
            Assert.True((await host.Users.DeleteAsync(bob)).Succeeded);
            Assert.Equal(new[] { "admin" }, host.Store.Current.Users.Select(u => u.Username));
        }

        [Fact]
        public async Task ResetPassword_ChangesTheHashAndTheSecurityStamp()
        {
            using IdentityTestHost host = new();
            AppUser admin = await CreateAsync(host, "admin", AuthRole.Admin);
            UserConfiguration before = Assert.Single(host.Store.Current.Users);

            string token = await host.Users.GeneratePasswordResetTokenAsync(admin);
            Assert.True((await host.Users.ResetPasswordAsync(admin, token, "another passphrase")).Succeeded);

            UserConfiguration after = Assert.Single(host.Store.Current.Users);
            Assert.NotEqual(before.PasswordHash, after.PasswordHash);
            Assert.NotEqual(before.SecurityStamp, after.SecurityStamp);
        }

        [Fact]
        public async Task Login_RightPassword_AnyCase_Succeeds()
        {
            using IdentityTestHost host = new();
            await CreateAsync(host, "Alice", AuthRole.Admin);

            LoginResult result = await host.Login.ValidateAsync(" alice ", GoodPassword);

            Assert.Equal(LoginStatus.Succeeded, result.Status);
            Assert.Equal("Alice", result.User!.Username);
        }

        [Fact]
        public async Task Login_WrongPasswordOrUnknownName_Fails()
        {
            using IdentityTestHost host = new();
            await CreateAsync(host, "alice", AuthRole.Admin);

            Assert.Equal(LoginStatus.Failed, (await host.Login.ValidateAsync("alice", "wrong passphrase")).Status);
            Assert.Equal(LoginStatus.Failed, (await host.Login.ValidateAsync("ghost", GoodPassword)).Status);
        }

        [Fact]
        public async Task Login_FiveFailures_LockTheAccountEvenForTheRightPassword()
        {
            using IdentityTestHost host = new();
            await CreateAsync(host, "alice", AuthRole.Admin);

            for (int i = 0; i < 5; i++)
            {
                await host.Login.ValidateAsync("alice", "wrong passphrase");
            }

            Assert.Equal(LoginStatus.LockedOut, (await host.Login.ValidateAsync("alice", GoodPassword)).Status);
            Assert.NotNull(Assert.Single(host.Store.Current.Users).LockoutEnd);
        }

        [Fact]
        public async Task Login_HashOfAnOlderFormat_IsRehashed()
        {
            PasswordHasher<AppUser> v2 = new(Options.Create(new PasswordHasherOptions { CompatibilityMode = PasswordHasherCompatibilityMode.IdentityV2 }));
            UserConfiguration old = new()
            {
                Id = "1",
                Username = "alice",
                PasswordHash = v2.HashPassword(new AppUser(), GoodPassword),
                SecurityStamp = "stamp",
                ConcurrencyStamp = "c1",
                Role = AuthRole.Admin,
                AccessFailedCount = 0,
                LockoutEnd = null,
                Passkeys = []
            };
            using IdentityTestHost host = new(old);

            Assert.Equal(LoginStatus.Succeeded, (await host.Login.ValidateAsync("alice", GoodPassword)).Status);

            Assert.NotEqual(old.PasswordHash, Assert.Single(host.Store.Current.Users).PasswordHash);
        }

        [Fact]
        public async Task Update_FromAStaleCopy_FailsWithConcurrencyFailure()
        {
            using IdentityTestHost host = new();
            await CreateAsync(host, "admin", AuthRole.Admin);
            await CreateAsync(host, "bob", AuthRole.User);
            AppUser stale = (await host.Users.FindByNameAsync("bob"))!;
            AppUser fresh = (await host.Users.FindByNameAsync("bob"))!;

            // e.g. an admin resets the password while a failed login of the same account is being checked
            string token = await host.Users.GeneratePasswordResetTokenAsync(fresh);
            Assert.True((await host.Users.ResetPasswordAsync(fresh, token, "another passphrase")).Succeeded);
            stale.AccessFailedCount = 1;
            IdentityResult result = await host.Users.UpdateAsync(stale);

            Assert.Equal("ConcurrencyFailure", ErrorCode(result));
            AppUser saved = (await host.Users.FindByNameAsync("bob"))!;
            Assert.True(await host.Users.CheckPasswordAsync(saved, "another passphrase"));
        }

        [Fact]
        public async Task Login_ParallelFailures_StillLockTheAccount()
        {
            using IdentityTestHost host = new();
            await CreateAsync(host, "alice", AuthRole.Admin);

            await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(async () =>
            {
                // Awaited by Task.WhenAll before host is disposed
                // ReSharper disable once AccessToDisposedClosure
                using IdentityTestHost.Scope scope = host.NewScope();
                await scope.Login.ValidateAsync("alice", "wrong passphrase");
            })));

            Assert.Equal(LoginStatus.LockedOut, (await host.Login.ValidateAsync("alice", GoodPassword)).Status);
        }

        [Fact]
        public async Task Create_NameWithSpaceOrAccent_IsAccepted()
        {
            using IdentityTestHost host = new();

            IdentityResult result = await host.Users.CreateAsync(new AppUser { UserName = "François Dupont", Role = AuthRole.Admin }, GoodPassword);

            Assert.True(result.Succeeded);
        }
    }
}
