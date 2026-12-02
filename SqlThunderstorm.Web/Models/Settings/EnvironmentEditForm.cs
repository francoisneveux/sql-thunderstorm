using System.ComponentModel.DataAnnotations;

namespace SqlThunderstorm.Web.Models.Settings
{
    /// <summary>Edit form for a single environment (the Settings page edits one environment at a time).</summary>
    public sealed record EnvironmentEditForm
    {
        /// <summary>Group the environment is stored in; null for a new environment.</summary>
        [StringLength(100)]
        public required string? OriginalGroup { get; init; }

        /// <summary>Name of the environment as currently stored; null for a new environment.</summary>
        [StringLength(100)]
        public required string? OriginalName { get; init; }

        /// <summary>Group the environment is saved into (changing it moves the environment).</summary>
        [Required(ErrorMessage = "Group is required")]
        [StringLength(100, ErrorMessage = "Group name must be at most 100 characters")]
        public required string Group { get; init; }

        [Required]
        public required EnvironmentForm Environment { get; init; }
    }
}
