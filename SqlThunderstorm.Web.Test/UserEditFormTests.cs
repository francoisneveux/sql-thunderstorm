using SqlThunderstorm.Web.Models.Configuration;
using SqlThunderstorm.Web.Models.Users;
using System.ComponentModel.DataAnnotations;

namespace SqlThunderstorm.Web.Test
{
    /// <summary>
    /// <see cref="UserEditForm"/> only bounds the input; the password policy is Identity's (see <see cref="AccountIdentityTests"/>).
    /// </summary>
    public class UserEditFormTests
    {
        private static IReadOnlyList<ValidationResult> Validate(string? password, string? confirmation)
        {
            UserEditForm form = new() { OriginalName = null, Name = "alice", Role = AuthRole.User, Password = password, PasswordConfirmation = confirmation };
            List<ValidationResult> results = [];
            Validator.TryValidateObject(form, new ValidationContext(form), results, validateAllProperties: true);

            return results;
        }

        [Theory]
        [InlineData("short")]
        [InlineData(null)]
        public void Password_UpTo256_IsLeftToIdentity(string? password)
        {
            Assert.Empty(Validate(password, password));
        }

        [Fact]
        public void Password_LongerThan256_IsRefused()
        {
            ValidationResult error = Assert.Single(Validate(new string('a', 257), new string('a', 257)));
            Assert.Contains(nameof(UserEditForm.Password), error.MemberNames);
        }

        [Theory]
        [InlineData("a password", "another one")]
        [InlineData("a password", "A password")]
        [InlineData("a password", null)]
        [InlineData(null, "a password")]
        public void Confirmation_Different_IsRefused(string? password, string? confirmation)
        {
            ValidationResult error = Assert.Single(Validate(password, confirmation));
            Assert.Contains(nameof(UserEditForm.PasswordConfirmation), error.MemberNames);
        }
    }
}
