using System.ComponentModel.DataAnnotations;

namespace SqlThunderstorm.Web.Models.Settings
{
    public sealed record DatabaseForm
    {
        [Required(ErrorMessage = "Database name is required")]
        [StringLength(128, ErrorMessage = "Database name must be at most 128 characters")]
        public required string Name { get; init; }

        [StringLength(128, ErrorMessage = "User name must be at most 128 characters")]
        public required string? Username { get; init; }

        /// <summary>New password typed by the user; empty means "keep the current one".</summary>
        [StringLength(256, ErrorMessage = "Password must be at most 256 characters")]
        public required string? Password { get; init; }

        /// <summary>Encrypted current password, round-tripped by the form (never plain text).</summary>
        [StringLength(4096)]
        public required string? PasswordToken { get; init; }

        public required bool ClearPassword { get; init; }
    }
}
