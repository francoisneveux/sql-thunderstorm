using System.Security.Claims;
using SqlThunderstorm.Web.Models.Account;
using SqlThunderstorm.Web.Models.Configuration;
using SqlThunderstorm.Web.Services;

namespace SqlThunderstorm.Web.Test
{
    /// <summary>
    /// <see cref="UserSession"/>: the login cookie stays valid only while its account exists with the same password;
    /// a role changed in Settings is applied to the open session.
    /// </summary>
    public class UserSessionTests
    {
        private static readonly UserConfiguration Alice = Account("1", "Alice", "stamp-1", AuthRole.Admin);

        private static UserConfiguration Account(string id, string name, string stamp, AuthRole role)
        {
            return new UserConfiguration { Id = id, Username = name, PasswordHash = "hash", SecurityStamp = stamp, ConcurrencyStamp = "c", Role = role, AccessFailedCount = 0, LockoutEnd = null, Passkeys = [] };
        }

        [Fact]
        public void CreatePrincipal_CarriesNameRoleAndPasswordStamp()
        {
            ClaimsPrincipal principal = UserSession.CreatePrincipal(Alice, "Cookies");

            Assert.Equal("Alice", principal.Identity!.Name);
            Assert.True(principal.IsInRole("Admin"));
            Assert.DoesNotContain(principal.Claims, c => c.Value.Contains("hash"));
        }

        [Fact]
        public void Check_SameAccount_IsValid()
        {
            SessionCheck check = UserSession.Check(UserSession.CreatePrincipal(Alice, "Cookies"), [Alice]);

            Assert.Equal(SessionStatus.Valid, check.Status);
        }

        [Fact]
        public void Check_AccountDeleted_IsRejected()
        {
            UserConfiguration bob = Account("2", "bob", "stamp-2", AuthRole.Admin);

            SessionCheck check = UserSession.Check(UserSession.CreatePrincipal(Alice, "Cookies"), [bob]);

            Assert.Equal(SessionStatus.Rejected, check.Status);
        }

        [Fact]
        public void Check_SecurityStampChanged_IsRejected()
        {
            UserConfiguration changed = Account("1", "Alice", "stamp-3", AuthRole.Admin);

            SessionCheck check = UserSession.Check(UserSession.CreatePrincipal(Alice, "Cookies"), [changed]);

            Assert.Equal(SessionStatus.Rejected, check.Status);
        }

        [Fact]
        public void Check_RoleChanged_IsRenewedWithTheNewRole()
        {
            UserConfiguration demoted = Account("1", "Alice", "stamp-1", AuthRole.User);

            SessionCheck check = UserSession.Check(UserSession.CreatePrincipal(Alice, "Cookies"), [demoted]);

            Assert.Equal(SessionStatus.Changed, check.Status);
            Assert.Same(demoted, check.User);
        }

        [Fact]
        public void Check_CookieWithoutStamp_IsRejected()
        {
            ClaimsPrincipal legacy = new(new ClaimsIdentity([new Claim(ClaimTypes.Name, "Alice"), new Claim(ClaimTypes.Role, "Admin")], "Cookies"));

            Assert.Equal(SessionStatus.Rejected, UserSession.Check(legacy, [Alice]).Status);
        }

        [Fact]
        public void IsAllowed_NoAccount_AllowsAnonymous()
        {
            Assert.True(UserSession.IsAllowed(new ClaimsPrincipal(new ClaimsIdentity()), []));
        }

        [Fact]
        public void IsAllowed_WithAccounts_RefusesAnonymous()
        {
            // e.g. a SignalR connection opened while the application was public, used after the first account was created
            Assert.False(UserSession.IsAllowed(new ClaimsPrincipal(new ClaimsIdentity()), [Alice]));
        }

        [Fact]
        public void IsAllowed_DeletedOrPasswordChanged_IsRefused()
        {
            ClaimsPrincipal principal = UserSession.CreatePrincipal(Alice, "Cookies");
            UserConfiguration changed = Account("1", "Alice", "stamp-9", AuthRole.Admin);
            UserConfiguration bob = Account("2", "bob", "stamp-2", AuthRole.Admin);

            Assert.False(UserSession.IsAllowed(principal, [changed]));
            Assert.False(UserSession.IsAllowed(principal, [bob]));
        }

        [Fact]
        public void IsAllowed_SameAccountOrRoleChanged_IsAllowed()
        {
            ClaimsPrincipal principal = UserSession.CreatePrincipal(Alice, "Cookies");
            UserConfiguration demoted = Account("1", "Alice", "stamp-1", AuthRole.User);

            Assert.True(UserSession.IsAllowed(principal, [Alice]));
            Assert.True(UserSession.IsAllowed(principal, [demoted]));
        }
    }
}
