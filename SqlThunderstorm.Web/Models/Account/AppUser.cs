using Microsoft.AspNetCore.Identity;
using SqlThunderstorm.Web.Models.Configuration;

namespace SqlThunderstorm.Web.Models.Account
{
    /// <summary>
    /// ASP.NET Core Identity's working copy of an account (<see cref="UserConfiguration"/> is the stored one).
    /// Mutable by design: Identity's UserManager sets the hash, the security stamp and the lockout on the object, then
    /// asks the store to save it (like <see cref="IdentityUser"/>, its base).
    /// </summary>
    public class AppUser : IdentityUser
    {
        public AuthRole Role { get; set; } = AuthRole.User;
    }
}
