using System.ComponentModel.DataAnnotations;

namespace SqlThunderstorm.Web.Models.Settings
{
    public sealed record GroupEditForm
    {
        /// <summary>Name of the group as currently stored; null for a new group.</summary>
        [StringLength(100)]
        public required string? OriginalName { get; init; }

        [Required(ErrorMessage = "Group name is required")]
        [StringLength(100, ErrorMessage = "Group name must be at most 100 characters")]
        public required string Name { get; init; }
    }
}
