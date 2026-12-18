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

        public static SessionCheck Check(ClaimsPrincipal principal, IReadOnlyList<UserConfiguration> users)
        {
            UserConfiguration? user = UserAccounts.FindById(users, principal.FindFirst(ClaimTypes.NameIdentifier)?.Value);
            string? stamp = principal.FindFirst(SecurityStampClaim)?.Value;
            SessionStatus status = user is null || stamp is null || !string.Equals(stamp, user.SecurityStamp, StringComparison.Ordinal)
                ? SessionStatus.Rejected
                : principal.IsInRole(user.Role.ToString()) && string.Equals(principal.Identity?.Name, user.Username, StringComparison.Ordinal)
                    ? SessionStatus.Valid
                    : SessionStatus.Changed;

            return new SessionCheck { Status = status, User = status == SessionStatus.Rejected ? null : user };
        }

        /// <summary>
        /// Whether <paramref name="principal"/> may still use the application: always while there is no account, else
        /// only a signed-in account that still exists with the same security stamp. Used where the cookie check of
        /// <c>OnValidatePrincipal</c> does not run, e.g. on every call of an open SignalR connection.
        /// </summary>
        public static bool IsAllowed(ClaimsPrincipal principal, IReadOnlyList<UserConfiguration> users)
        {
            bool allowed = users.Count == 0
                || (principal.Identity?.IsAuthenticated == true && Check(principal, users).Status != SessionStatus.Rejected);

            return allowed;
        }
    }
}
