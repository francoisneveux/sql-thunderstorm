using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using SqlThunderstorm.Web.Models.Configuration;

namespace SqlThunderstorm.Web.Services
{
    /// <summary>
    /// Checks a user name/password against the accounts of <c>SqlThunderstorm:Auth</c>. User names are
    /// case-insensitive; passwords are compared in constant time (on their SHA-256 hashes).
    /// </summary>
    public class LoginValidator(IOptions<AuthOptions> options)
    {
        private readonly IReadOnlyList<AuthUserOptions> _accounts = Accounts(options.Value);

        /// <summary>The configured accounts with both a user name and a password.</summary>
        public static IReadOnlyList<AuthUserOptions> Accounts(AuthOptions options)
        {
            List<AuthUserOptions> accounts = [new AuthUserOptions { Username = options.Username, Password = options.Password, Role = options.Role }];
            accounts.AddRange(options.Users);

            return accounts
                .Where(a => !string.IsNullOrWhiteSpace(a.Username) && !string.IsNullOrEmpty(a.Password))
                .ToList();
        }

        /// <summary>The matching account (canonical user name and role), or null when the credentials are wrong.</summary>
        public AuthUserOptions? Validate(string username, string password)
        {
            byte[] typedHash = SHA256.HashData(Encoding.UTF8.GetBytes(password));
            AuthUserOptions? matched = null;

            foreach (AuthUserOptions account in _accounts)
            {
                byte[] expectedHash = SHA256.HashData(Encoding.UTF8.GetBytes(account.Password!));
                bool passwordMatches = CryptographicOperations.FixedTimeEquals(typedHash, expectedHash);
                if (passwordMatches && matched is null && string.Equals(account.Username!.Trim(), username.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    matched = new AuthUserOptions { Username = account.Username.Trim(), Password = null, Role = account.Role };
                }
            }

            return matched;
        }
    }
}
