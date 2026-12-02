using System.ComponentModel.DataAnnotations;

namespace SqlThunderstorm.Web.Models.Account
{
    /// <summary>Login form of <c>/Account/Login</c>.</summary>
    public sealed record LoginForm
    {
        [Required(ErrorMessage = "User name is required")]
        [StringLength(128, ErrorMessage = "User name must be at most 128 characters")]
        public required string Username { get; init; }

        [Required(ErrorMessage = "Password is required")]
        [StringLength(256, ErrorMessage = "Password must be at most 256 characters")]
        public required string Password { get; init; }

        /// <summary>Local URL to go back to after the login (only local URLs are followed).</summary>
        [StringLength(2048)]
        public required string? ReturnUrl { get; init; }
    }
}
