using System.ComponentModel.DataAnnotations;

namespace SqlThunderstorm.Web.Models.QueryExecution
{
    public class ExecuteQueryRequest
    {
        [Required(ErrorMessage = "A group must be selected")]
        [StringLength(100, MinimumLength = 1, ErrorMessage = "Group name must be between 1 and 100 characters")]
        public required string Group { get; init; }

        [Required(ErrorMessage = "At least one environment must be selected")]
        [MinLength(1, ErrorMessage = "At least one environment must be selected")]
        public required IReadOnlyList<string> Environments { get; init; }

        [Required(ErrorMessage = "Query is required")]
        [StringLength(100000, MinimumLength = 1, ErrorMessage = "Query must be between 1 and 100000 characters")]
        public required string Query { get; init; }
    }
}
