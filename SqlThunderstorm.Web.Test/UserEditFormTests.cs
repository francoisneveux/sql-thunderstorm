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
        private static IReadOnlyList<ValidationResult> Validate(string? password)
        {
            UserEditForm form = new() { OriginalName = null, Name = "alice", Role = AuthRole.User, Password = password };
            List<ValidationResult> results = [];
            Validator.TryValidateObject(form, new ValidationContext(form), results, validateAllProperties: true);

            return results;
        }

        [Theory]
        [InlineData("short")]
        [InlineData(null)]
        public void Password_UpTo256_IsLeftToIdentity(string? password)
        {
            Assert.Empty(Validate(password));
        }

        [Fact]
        public void Password_LongerThan256_IsRefused()
        {
            ValidationResult error = Assert.Single(Validate(new string('a', 257)));
            Assert.Contains(nameof(UserEditForm.Password), error.MemberNames);
        }
    }
}
