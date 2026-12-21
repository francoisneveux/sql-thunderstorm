using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using SqlThunderstorm.Web.Models.Account;

namespace SqlThunderstorm.Web.Services
{
    /// <summary>
    /// Registration of the login accounts: ASP.NET Core Identity's UserManager and SignInManager (password check,
    /// lockout) over <see cref="JsonUserStore"/>. Password policy of NIST SP 800-63B by default (12 characters, 4
    /// distinct, no composition rule), lockout 15 minutes after 5 failures; both overridable in
    /// <c>SqlThunderstorm:Auth:PasswordPolicy</c> (Identity's <see cref="PasswordOptions"/>) and
    /// <c>SqlThunderstorm:Auth:Lockout</c> (<see cref="LockoutOptions"/>). Passkeys (WebAuthn) are Identity's too
    /// (<c>SignInManager</c>'s passkey methods, <c>PasskeyHandler</c>), configured in <c>SqlThunderstorm:Auth:Passkey</c>
    /// (<see cref="IdentityPasskeyOptions"/>: <c>ServerDomain</c> behind a proxy that changes the host...). Their ceremony
    /// state lives in the <see cref="IdentityConstants.TwoFactorUserIdScheme"/> cookie (<see cref="AddPasskeyStateCookie"/>).
    /// </summary>
    public static class AccountServices
    {
        public const string PasswordPolicySection = "SqlThunderstorm:Auth:PasswordPolicy";
        public const string LockoutSection = "SqlThunderstorm:Auth:Lockout";
        public const string PasskeySection = "SqlThunderstorm:Auth:Passkey";
        public const string PasskeyStateCookieName = "sqlthunderstorm.passkey";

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
            services.Configure<IdentityPasskeyOptions>(options =>
            {
                // The account must be proven by the device (PIN, fingerprint...): the passkey replaces the password
                options.UserVerificationRequirement = "required";
                options.ResidentKeyRequirement = "required";
                configuration.GetSection(PasskeySection).Bind(options);
            });
            services.AddScoped<LoginValidator>();
            services.AddScoped<PasskeyService>();

            return services;
        }

        /// <summary>
        /// Cookie of SignInManager's passkey ceremonies: the challenge sent with the options, read back (once) when the
        /// browser returns the signed credential. Short-lived; it never authenticates a request.
        /// </summary>
        public static AuthenticationBuilder AddPasskeyStateCookie(this AuthenticationBuilder builder)
        {
            return builder.AddCookie(IdentityConstants.TwoFactorUserIdScheme, options =>
            {
                options.Cookie.Name = PasskeyStateCookieName;
                options.Cookie.HttpOnly = true;
                options.Cookie.SameSite = SameSiteMode.Strict;
                options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
                options.ExpireTimeSpan = TimeSpan.FromMinutes(5);
            });
        }
    }
}
