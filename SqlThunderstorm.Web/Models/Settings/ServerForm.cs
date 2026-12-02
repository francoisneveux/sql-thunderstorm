using System.ComponentModel.DataAnnotations;
using SqlThunderstorm.Domain.Entities;

namespace SqlThunderstorm.Web.Models.Settings
{
    public sealed record ServerForm
    {
        [EnumDataType(typeof(DatabaseEngine), ErrorMessage = "Unknown database engine")]
        public required DatabaseEngine Engine { get; init; }

        [Required(ErrorMessage = "Host name is required")]
        [StringLength(253, ErrorMessage = "Host name must be at most 253 characters")]
        public required string HostName { get; init; }

        [Range(1, 65535, ErrorMessage = "Port must be between 1 and 65535")]
        public required int Port { get; init; }

        [StringLength(128, ErrorMessage = "User name must be at most 128 characters")]
        public required string? DefaultUserName { get; init; }

        /// <summary>New password typed by the user; empty means "keep the current one".</summary>
        [StringLength(256, ErrorMessage = "Password must be at most 256 characters")]
        public required string? DefaultPassword { get; init; }

        /// <summary>Encrypted current password, round-tripped by the form (never plain text).</summary>
        [StringLength(4096)]
        public required string? DefaultPasswordToken { get; init; }

        public required bool ClearDefaultPassword { get; init; }

        /// <summary>
        /// Oracle only: service whose schemas "Browse" lists (an Oracle connection needs one). Not saved: the page
        /// prefills it with the service of the server's first database.
        /// </summary>
        [StringLength(128, ErrorMessage = "Service name must be at most 128 characters")]
        public required string? ServiceName { get; init; }

        [Required(ErrorMessage = "A server needs at least one database")]
        [MinLength(1, ErrorMessage = "A server needs at least one database")]
        public required IReadOnlyList<DatabaseForm> Databases { get; init; }
    }
}
