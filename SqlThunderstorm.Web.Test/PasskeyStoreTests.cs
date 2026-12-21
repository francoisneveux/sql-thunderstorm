using Microsoft.AspNetCore.Identity;
using SqlThunderstorm.Web.Models.Account;
using SqlThunderstorm.Web.Models.Configuration;
using SqlThunderstorm.Web.Services;
using System.Buffers.Text;

namespace SqlThunderstorm.Web.Test
{
    /// <summary>
    /// Passkeys through ASP.NET Core Identity's UserManager over <see cref="JsonUserStore"/> (stored on the account,
    /// found by credential id), their removal by <see cref="PasskeyService"/> (new security stamp), and a passkey
    /// sign-in that Identity cannot verify. The WebAuthn ceremony itself (signatures) is Identity's, not tested here.
    /// </summary>
    public class PasskeyStoreTests
    {
        private const string GoodPassword = "correct horse battery";

        private static UserPasskeyInfo Passkey(byte id, string name = "Laptop")
        {
            return new UserPasskeyInfo([id, 2, 3], [4, 5, 6], new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.Zero), 0,
                ["internal"], isUserVerified: true, isBackupEligible: true, isBackedUp: false, [7], [8])
            {
                Name = name
            };
        }

        private static async Task<AppUser> CreateAsync(IdentityTestHost host, string name, AuthRole role)
        {
            AppUser user = new() { UserName = name, Role = role };
            IdentityResult result = await host.Users.CreateAsync(user, GoodPassword);
            Assert.True(result.Succeeded, string.Join(", ", result.Errors.Select(e => e.Code)));

            return user;
        }

        [Fact]
        public async Task AddOrUpdatePasskey_IsStoredOnTheAccount_AndFoundByCredentialId()
        {
            using IdentityTestHost host = new();
            AppUser alice = await CreateAsync(host, "alice", AuthRole.Admin);
            AppUser bob = await CreateAsync(host, "bob", AuthRole.User);

            IdentityResult result = await host.Users.AddOrUpdatePasskeyAsync(bob, Passkey(1, "Phone"));

            Assert.True(result.Succeeded);
            PasskeyConfiguration stored = Assert.Single(UserAccounts.FindById(host.Store.Current.Users, bob.Id)!.Passkeys);
            Assert.Equal(Base64Url.EncodeToString([1, 2, 3]), stored.CredentialId);
            Assert.Equal("Phone", stored.Name);
            Assert.Empty(UserAccounts.FindById(host.Store.Current.Users, alice.Id)!.Passkeys);
            Assert.Equal(bob.Id, (await host.Users.FindByPasskeyIdAsync([1, 2, 3]))?.Id);
            Assert.Null(await host.Users.FindByPasskeyIdAsync([9, 9, 9]));
        }

        [Fact]
        public async Task AddOrUpdatePasskey_SameCredential_UpdatesIt()
        {
            using IdentityTestHost host = new();
            AppUser alice = await CreateAsync(host, "alice", AuthRole.Admin);
            await host.Users.AddOrUpdatePasskeyAsync(alice, Passkey(1, "Laptop"));

            AppUser reread = (await host.Users.FindByIdAsync(alice.Id))!;
            UserPasskeyInfo passkey = (await host.Users.GetPasskeyAsync(reread, [1, 2, 3]))!;
            passkey.SignCount = 5;
            IdentityResult result = await host.Users.AddOrUpdatePasskeyAsync(reread, passkey);

            Assert.True(result.Succeeded);
            Assert.Equal(5u, Assert.Single(Assert.Single(host.Store.Current.Users).Passkeys).SignCount);
        }

        [Fact]
        public async Task Remove_DeletesThePasskey_AndRenewsTheSecurityStamp()
        {
            using IdentityTestHost host = new();
            AppUser alice = await CreateAsync(host, "alice", AuthRole.Admin);
            await host.Users.AddOrUpdatePasskeyAsync(alice, Passkey(1));
            await host.Users.AddOrUpdatePasskeyAsync(alice, Passkey(2));
            string stampBefore = Assert.Single(host.Store.Current.Users).SecurityStamp;

            bool removed = await host.Passkeys.RemoveAsync(alice.Id, Base64Url.EncodeToString([1, 2, 3]));

            Assert.True(removed);
            UserConfiguration after = Assert.Single(host.Store.Current.Users);
            Assert.Equal(Base64Url.EncodeToString([2, 2, 3]), Assert.Single(after.Passkeys).CredentialId);
            Assert.NotEqual(stampBefore, after.SecurityStamp);
        }

        [Theory]
        [InlineData("CQkJ")] // unknown credential
        [InlineData("not base64url!")]
        [InlineData("")]
        public async Task Remove_UnknownOrInvalidId_ChangesNothing(string id)
        {
            using IdentityTestHost host = new();
            AppUser alice = await CreateAsync(host, "alice", AuthRole.Admin);
            await host.Users.AddOrUpdatePasskeyAsync(alice, Passkey(1));
            UserConfiguration before = Assert.Single(host.Store.Current.Users);

            bool removed = await host.Passkeys.RemoveAsync(alice.Id, id);

            Assert.False(removed);
            UserConfiguration after = Assert.Single(host.Store.Current.Users);
            Assert.Single(after.Passkeys);
            Assert.Equal(before.SecurityStamp, after.SecurityStamp);
        }

        [Fact]
        public async Task PasswordChange_KeepsThePasskeys()
        {
            using IdentityTestHost host = new();
            AppUser alice = await CreateAsync(host, "alice", AuthRole.Admin);
            await host.Users.AddOrUpdatePasskeyAsync(alice, Passkey(1));

            AppUser reread = (await host.Users.FindByIdAsync(alice.Id))!;
            IdentityResult result = await host.Users.ResetPasswordAsync(reread, await host.Users.GeneratePasswordResetTokenAsync(reread), "another long passphrase");

            Assert.True(result.Succeeded);
            Assert.Single(Assert.Single(host.Store.Current.Users).Passkeys);
        }

        [Fact]
        public async Task PasskeyLogin_WithoutPendingChallenge_Fails()
        {
            using IdentityTestHost host = new();
            AppUser alice = await CreateAsync(host, "alice", AuthRole.Admin);
            await host.Users.AddOrUpdatePasskeyAsync(alice, Passkey(1));

            LoginResult result = await host.Login.ValidatePasskeyAsync("""{"id":"AQID","rawId":"AQID","type":"public-key","response":{}}""");

            Assert.Equal(LoginStatus.Failed, result.Status);
            Assert.Null(result.User);
        }
    }
}
