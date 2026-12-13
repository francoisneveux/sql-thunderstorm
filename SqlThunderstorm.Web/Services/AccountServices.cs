using Microsoft.AspNetCore.Identity;
using SqlThunderstorm.Web.Models.Account;

namespace SqlThunderstorm.Web.Services
{
    /// <summary>
    /// Registration of the login accounts: ASP.NET Core Identity's UserManager and SignInManager (password check,
    /// lockout) over <see cref="JsonUserStore"/>. Password policy of NIST SP 800-63B by default (12 characters, 4
    /// distinct, no composition rule), lockout 15 minutes after 5 failures; both overridable in
    /// <c>SqlThunderstorm:Auth:PasswordPolicy</c> (Identity's <see cref="PasswordOptions"/>) and
    /// <c>SqlThunderstorm:Auth:Lockout</c> (<see cref="LockoutOptions"/>).
    /// </summary>
    public static class AccountServices
    {
        public const string PasswordPolicySection = "SqlThunderstorm:Auth:PasswordPolicy";
        public const string LockoutSection = "SqlThunderstorm:Auth:Lockout";

        public static IServiceCollection AddAccounts(this IServiceCollection services, IConfiguration configuration)
        {
            services.AddIdentityCore<AppUser>(options =>
                {
                    options.Password.RequiredLength = 12;
                    options.Password.RequiredUniqueChars = 4;
                    options.Password.RequireDigit = false;
                    options.Password.RequireLowercase = false;
                    options.Password.RequireUppercase = false;
                    options.Password.RequireNonAlphanumeric = false;
                    options.Lockout.MaxFailedAccessAttempts = 5;
                    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
                    options.Lockout.AllowedForNewUsers = true;
                    // Any character (spaces, accents): a name typed by hand must not make every save of its account fail
                    options.User.AllowedUserNameCharacters = "";
                    configuration.GetSection(PasswordPolicySection).Bind(options.Password);
                    configuration.GetSection(LockoutSection).Bind(options.Lockout);
                })
                .AddUserStore<JsonUserStore>()
                .AddSignInManager()
                // Only the password reset token of an admin's "new password" (no e-mail, phone or authenticator)
                .AddTokenProvider<DataProtectorTokenProvider<AppUser>>(TokenOptions.DefaultProvider);
            services.AddScoped<LoginValidator>();

            return services;
        }
    }
}
