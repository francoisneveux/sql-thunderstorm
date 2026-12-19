using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using SqlThunderstorm.Web.Models.Account;
using SqlThunderstorm.Web.Models.Configuration;
using System.Security.Claims;

namespace SqlThunderstorm.Web.Services
{
    /// <summary>
    /// Content of the login cookie (account id, name, role, Identity security stamp) and its check on every request
    /// (<c>CookieAuthenticationEvents.OnValidatePrincipal</c>) and every SignalR call: a session ends when its account is
    /// deleted or its security stamp changed (new password), and follows a rename or a role change made in Settings.
    /// </summary>
    public static class UserSession
    {
        /// <summary>Claim type ASP.NET Core Identity uses for the security stamp.</summary>
        public const string SecurityStampClaim = "AspNet.Identity.SecurityStamp";

        public static ClaimsPrincipal CreatePrincipal(UserConfiguration user, string authenticationType)
        {
            ClaimsIdentity identity = new(
                [
                    new Claim(ClaimTypes.NameIdentifier, user.Id),
                    new Claim(ClaimTypes.Name, user.Username),
                    new Claim(ClaimTypes.Role, user.Role.ToString()),
                    new Claim(SecurityStampClaim, user.SecurityStamp)
                ],
                authenticationType);

            return new ClaimsPrincipal(identity);
        }

        /// <summary>Opens (or reissues) the login cookie of <paramref name="user"/>, e.g. after a login or a new security stamp.</summary>
        public static Task SignInAsync(HttpContext context, UserConfiguration user)
        {
            return context.SignInAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                CreatePrincipal(user, CookieAuthenticationDefaults.AuthenticationScheme));
        }

        /// <summary>The account of the session; null when it was deleted or its security stamp changed (the session ends).</summary>
        public static UserConfiguration? FindUser(ClaimsPrincipal principal, IReadOnlyList<UserConfiguration> users)
        {
            UserConfiguration? user = UserAccounts.FindById(users, principal.FindFirstValue(ClaimTypes.NameIdentifier));

            return user?.SecurityStamp == principal.FindFirstValue(SecurityStampClaim) ? user : null;
        }

        /// <summary>False when the account was renamed or its role changed since the cookie was issued.</summary>
        public static bool IsUpToDate(ClaimsPrincipal principal, UserConfiguration user)
        {
            return principal.Identity?.Name == user.Username && principal.IsInRole(user.Role.ToString());
        }

        /// <summary>
        /// Whether <paramref name="principal"/> may still use the application: always while there is no account, else
        /// only with a valid session. Used where the cookie check of <c>OnValidatePrincipal</c> does not run, e.g. on
        /// every call of an open SignalR connection.
        /// </summary>
        public static bool IsAllowed(ClaimsPrincipal principal, IReadOnlyList<UserConfiguration> users)
        {
            return users.Count == 0 || FindUser(principal, users) is not null;
        }
    }
}
