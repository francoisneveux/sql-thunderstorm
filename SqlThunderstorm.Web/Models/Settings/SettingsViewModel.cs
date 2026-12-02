namespace SqlThunderstorm.Web.Models.Settings
{
    public sealed record SettingsViewModel
    {
        /// <summary>Groups shown in the sidebar (already filtered).</summary>
        public required IReadOnlyList<GroupSummary> Groups { get; init; }

        /// <summary>All group names, for the environment's group selector.</summary>
        public required IReadOnlyList<string> GroupNames { get; init; }

        public required string? Filter { get; init; }

        /// <summary>Environment open in the editor, if any.</summary>
        public required EnvironmentEditForm? Editor { get; init; }

        /// <summary>Group open in the editor, if any (only when no environment is open).</summary>
        public required GroupEditForm? GroupEditor { get; init; }

        /// <summary>Number of environments in the group open in <see cref="GroupEditor"/>.</summary>
        public required int GroupEditorEnvironmentCount { get; init; }

        /// <summary>Indexes of the servers rendered expanded.</summary>
        public required IReadOnlyList<int> OpenServers { get; init; }

        /// <summary>Databases found by "Browse" on one server of the editor, if it was just clicked.</summary>
        public required ServerBrowse? Browse { get; init; }

        public required string ConfigFilePath { get; init; }
    }
}
