using SqlThunderstorm.Web.Models.Account;
using SqlThunderstorm.Web.Models.Passkeys;
using System.ComponentModel.DataAnnotations;

namespace SqlThunderstorm.Web.Test
{
    /// <summary>A passkey always gets a name when it is added.</summary>
    public class PasskeyAddFormTests
    {
        private static IReadOnlyList<ValidationResult> Validate(string name)
        {
            PasskeyAddForm form = new() { CredentialJson = "{}", Name = name };
            List<ValidationResult> results = [];
            Validator.TryValidateObject(form, new ValidationContext(form), results, validateAllProperties: true);

            return results;
        }

        [Fact]
        public void Name_Given_IsAccepted()
        {
            Assert.Empty(Validate("Work laptop"));
        }

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        public void Name_Blank_IsRefused(string name)
        {
            ValidationResult error = Assert.Single(Validate(name));
            Assert.Contains(nameof(PasskeyAddForm.Name), error.MemberNames);
        }

        [Fact]
        public void Name_TooLong_IsRefused()
        {
            Assert.Single(Validate(new string('a', PasskeyLimits.NameLength + 1)));
        }
    }
}
