using System.ComponentModel.DataAnnotations;

namespace SqlThunderstorm.Web.Models.Settings
{
    public sealed record EnvironmentForm
    {
        [Required(ErrorMessage = "Environment name is required")]
        [StringLength(100, ErrorMessage = "Environment name must be at most 100 characters")]
        public required string Name { get; init; }

        [Required(ErrorMessage = "An environment needs at least one server")]
        [MinLength(1, ErrorMessage = "An environment needs at least one server")]
        public required IReadOnlyList<ServerForm> Servers { get; init; }
    }
}
