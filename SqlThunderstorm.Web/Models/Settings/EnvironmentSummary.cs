using SqlThunderstorm.Domain.Entities;

namespace SqlThunderstorm.Web.Models.Settings
{
    public sealed record EnvironmentSummary
    {
        public required string Name { get; init; }

        public required int ServerCount { get; init; }

        public required int DatabaseCount { get; init; }

        /// <summary>Engines of its servers (logos).</summary>
        public required IReadOnlyList<DatabaseEngine> Engines { get; init; }
    }
}
