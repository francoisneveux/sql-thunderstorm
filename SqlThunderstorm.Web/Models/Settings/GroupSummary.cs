using SqlThunderstorm.Domain.Entities;

namespace SqlThunderstorm.Web.Models.Settings
{
    public sealed record GroupSummary
    {
        public required string Name { get; init; }

        /// <summary>Environments of the group shown in the sidebar (already filtered).</summary>
        public required IReadOnlyList<EnvironmentSummary> Environments { get; init; }

        public required int TotalEnvironmentCount { get; init; }

        /// <summary>Engines of its servers (logos).</summary>
        public required IReadOnlyList<DatabaseEngine> Engines { get; init; }
    }
}
