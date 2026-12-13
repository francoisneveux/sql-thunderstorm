using I18Next.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using SqlThunderstorm.Domain.Entities;
using SqlThunderstorm.Web.Localization;
using SqlThunderstorm.Web.Models.Configuration;
using SqlThunderstorm.Web.Models.Settings;
using SqlThunderstorm.Web.Services;

namespace SqlThunderstorm.Web.Controllers
{
    /// <summary>
    /// Master-detail editor. The sidebar lists groups and their environments; the main pane edits either
    /// one group (name) or one environment (servers, databases) and saves only that item. Adding or
    /// removing a server/database posts the form to a dedicated action that re-renders it (no JS).
    /// "Browse" does the same: it lists the databases of one server with the credentials of the form (typed password
    /// included, even if not saved yet) and re-renders the form with them as checkboxes in a modal; "Add selected" appends the
    /// ones ticked.
    /// </summary>
    [Authorize(Policy = AuthPolicies.Settings)]
    [AutoValidateAntiforgeryToken]
    public class SettingsController(
        ISqlThunderstormConfigurationStore configurationStore,
        SettingsFormMapper mapper,
        DatabaseBrowser databaseBrowser,
        II18Next i18N) : Controller
    {
        public const string MessageTempDataKey = "SettingsMessage";
        private const int DefaultSqlServerPort = 1433;
        // The forms post with the names of the view model (Editor.Environment.Name...): their tag helpers bind and show errors
        private const string EditorPrefix = nameof(SettingsViewModel.Editor);
        private const string EnvironmentPrefix = $"{EditorPrefix}.{nameof(EnvironmentEditForm.Environment)}";

        private readonly Translations.SettingsNamespace _text = i18N.Settings();

        // ---------------------------------------------------------------- navigation

        [HttpGet]
        public IActionResult Index(string? group, string? env, string? q)
        {
            IReadOnlyList<GroupConfiguration> groups = configurationStore.Current.Groups;
            IActionResult result;

            GroupConfiguration? selectedGroup = group is null
                ? FirstVisibleGroup(groups, q)
                : FindGroup(groups, group);
            EnvironmentConfiguration? selectedEnvironment = selectedGroup is null
                ? null
                : env is not null
                    ? FindEnvironment(selectedGroup, env)
                    : group is null ? selectedGroup.Environments.FirstOrDefault() : null;

            if (selectedGroup is not null && selectedEnvironment is not null)
            {
                EnvironmentEditForm editor = new()
                {
                    OriginalGroup = selectedGroup.Name,
                    OriginalName = selectedEnvironment.Name,
                    Group = selectedGroup.Name,
                    Environment = mapper.ToForm(selectedEnvironment)
                };
                IReadOnlyList<int> openServers = selectedEnvironment.Servers.Length == 1 ? [0] : [];
                result = View(BuildViewModel(editor, null, q, openServers));
            }
            else if (selectedGroup is not null)
            {
                result = View(BuildViewModel(null, new GroupEditForm { OriginalName = selectedGroup.Name, Name = selectedGroup.Name }, q, []));
            }
            else
            {
                result = View(BuildViewModel(null, null, q, []));
            }

            return result;
        }

        [HttpGet]
        public IActionResult NewGroup(string? q)
        {
            return View(nameof(Index), BuildViewModel(null, new GroupEditForm { OriginalName = null, Name = "" }, q, []));
        }

        [HttpGet]
        public IActionResult New(string group, string? q)
        {
            EnvironmentEditForm editor = new()
            {
                OriginalGroup = null,
                OriginalName = null,
                Group = group,
                Environment = new EnvironmentForm { Name = "", Servers = [NewServer()] }
            };

            return View(nameof(Index), BuildViewModel(editor, null, q, [0]));
        }

        // ---------------------------------------------------------------- groups

        [HttpPost]
        public async Task<IActionResult> SaveGroup([Bind(Prefix = nameof(SettingsViewModel.GroupEditor))] GroupEditForm form, string? q, CancellationToken cancellationToken)
        {
            IActionResult result;
            string name = form.Name.Trim();

            bool nameTaken = !string.IsNullOrEmpty(name)
                && !SameName(name, form.OriginalName)
                && FindGroup(configurationStore.Current.Groups, name) is not null;
            if (nameTaken)
            {
                ModelState.AddModelError($"{nameof(SettingsViewModel.GroupEditor)}.{nameof(GroupEditForm.Name)}", await _text.GroupExistsAsync(name: name));
            }

            if (ModelState.IsValid)
            {
                await configurationStore.UpdateAsync(current => form.OriginalName is null
                    ? new SqlThunderstormConfiguration
                    {
                        Groups = [.. current.Groups, new GroupConfiguration { Name = name, Environments = [] }],
                        Users = current.Users
                    }
                    : new SqlThunderstormConfiguration
                    {
                        Groups = current.Groups
                            .Select(g => SameName(g.Name, form.OriginalName) ? new GroupConfiguration { Name = name, Environments = g.Environments } : g)
                            .ToArray(),
                        Users = current.Users
                    },
                    cancellationToken);
                TempData[MessageTempDataKey] = await _text.GroupSavedAsync(name: name);
                result = RedirectToAction(nameof(Index), new { group = name, q });
            }
            else
            {
                result = View(nameof(Index), BuildViewModel(null, form, q, []));
            }

            return result;
        }

        [HttpPost]
        public async Task<IActionResult> DeleteGroup(string originalName, string? q, CancellationToken cancellationToken)
        {
            await configurationStore.UpdateAsync(
                current => new SqlThunderstormConfiguration
                {
                    Groups = current.Groups.Where(g => !SameName(g.Name, originalName)).ToArray(),
                    Users = current.Users
                },
                cancellationToken);
            TempData[MessageTempDataKey] = await _text.GroupDeletedAsync(name: originalName);

            return RedirectToAction(nameof(Index), new { q });
        }

        // ---------------------------------------------------------------- environments

        [HttpPost]
        public async Task<IActionResult> Save([Bind(Prefix = nameof(SettingsViewModel.Editor))] EnvironmentEditForm form, string? q, CancellationToken cancellationToken)
        {
            IActionResult result;

            await ValidateEnvironmentAsync(form);

            if (ModelState.IsValid)
            {
                EnvironmentConfiguration environment = mapper.ToConfiguration(form.Environment);
                string targetGroup = FindGroup(configurationStore.Current.Groups, form.Group)!.Name;
                await configurationStore.UpdateAsync(
                    current => MoveEnvironment(current, form.OriginalGroup, form.OriginalName, targetGroup, environment),
                    cancellationToken);
                TempData[MessageTempDataKey] = await _text.EnvironmentSavedAsync(name: environment.Name, group: targetGroup);
                result = RedirectToAction(nameof(Index), new { group = targetGroup, env = environment.Name, q });
            }
            else
            {
                EnvironmentEditForm normalized = form with { Environment = mapper.Normalize(form.Environment) };
                result = View(nameof(Index), BuildViewModel(normalized, null, q, ServersWithErrors(form.Environment.Servers.Count)));
            }

            return result;
        }

        [HttpPost]
        public async Task<IActionResult> Delete(string originalGroup, string originalName, string? q, CancellationToken cancellationToken)
        {
            await configurationStore.UpdateAsync(
                current => MoveEnvironment(current, originalGroup, originalName, null, null),
                cancellationToken);
            TempData[MessageTempDataKey] = await _text.EnvironmentDeletedAsync(name: originalName, group: originalGroup);

            return RedirectToAction(nameof(Index), new { group = originalGroup, q });
        }

        [HttpPost]
        public IActionResult AddServer([Bind(Prefix = nameof(SettingsViewModel.Editor))] EnvironmentEditForm form, string? q)
        {
            int newIndex = form.Environment.Servers.Count;

            return Edit(form, q, [newIndex], env => env with { Servers = [.. env.Servers, NewServer()] });
        }

        [HttpPost]
        public IActionResult RemoveServer([Bind(Prefix = nameof(SettingsViewModel.Editor))] EnvironmentEditForm form, string? q, int server)
        {
            return Edit(form, q, [], env => env with { Servers = RemoveAt(env.Servers, server) });
        }

        [HttpPost]
        public IActionResult AddDatabase([Bind(Prefix = nameof(SettingsViewModel.Editor))] EnvironmentEditForm form, string? q, int server)
        {
            return Edit(form, q, [server], env => env with
            {
                Servers = UpdateAt(env.Servers, server, srv => srv with { Databases = [.. srv.Databases, NewDatabase()] })
            });
        }

        [HttpPost]
        public IActionResult RemoveDatabase([Bind(Prefix = nameof(SettingsViewModel.Editor))] EnvironmentEditForm form, string? q, int server, int database)
        {
            return Edit(form, q, [server], env => env with
            {
                Servers = UpdateAt(env.Servers, server, srv => srv with { Databases = RemoveAt(srv.Databases, database) })
            });
        }

        // ---------------------------------------------------------------- browse the databases of a server

        [HttpPost]
        public async Task<IActionResult> BrowseDatabases([Bind(Prefix = nameof(SettingsViewModel.Editor))] EnvironmentEditForm form, string? q, int server, CancellationToken cancellationToken)
        {
            IActionResult result;

            if (server < 0 || server >= form.Environment.Servers.Count)
            {
                result = BadRequest();
            }
            else
            {
                ServerForm serverForm = form.Environment.Servers[server];
                DatabaseListResult list = await databaseBrowser.ListDatabasesAsync(serverForm, cancellationToken);
                ServerBrowse browse = new()
                {
                    ServerIndex = server,
                    Databases = ServerDatabaseSelection.Mark(serverForm, list.Databases),
                    ErrorMessage = list.ErrorMessage
                };
                result = Edit(form, q, [server], env => env, browse);
            }

            return result;
        }

        [HttpPost]
        public IActionResult AddDatabases([Bind(Prefix = nameof(SettingsViewModel.Editor))] EnvironmentEditForm form, string? q, int server, string[]? selected)
        {
            return Edit(form, q, [server], env => env with
            {
                Servers = UpdateAt(env.Servers, server, srv => ServerDatabaseSelection.Add(srv, selected ?? []))
            });
        }

        // ---------------------------------------------------------------- helpers

        private ViewResult Edit(
            EnvironmentEditForm form,
            string? q,
            IReadOnlyList<int> openServers,
            Func<EnvironmentForm, EnvironmentForm> change,
            ServerBrowse? browse = null)
        {
            EnvironmentEditForm edited = form with { Environment = change(mapper.Normalize(form.Environment)) };

            // Structural edits are not saves: don't show validation errors for half-filled rows.
            ModelState.Clear();

            return View(nameof(Index), BuildViewModel(edited, null, q, openServers, browse));
        }

        private SettingsViewModel BuildViewModel(
            EnvironmentEditForm? editor,
            GroupEditForm? groupEditor,
            string? filter,
            IReadOnlyList<int> openServers,
            ServerBrowse? browse = null)
        {
            IReadOnlyList<GroupConfiguration> groups = configurationStore.Current.Groups;
            GroupConfiguration? editedGroup = groupEditor?.OriginalName is null ? null : FindGroup(groups, groupEditor.OriginalName);

            SettingsViewModel model = new()
            {
                Groups = FilterGroups(groups, filter),
                GroupNames = groups.Select(g => g.Name).ToList(),
                Filter = filter,
                Editor = editor,
                GroupEditor = groupEditor,
                GroupEditorEnvironmentCount = editedGroup?.Environments.Length ?? 0,
                OpenServers = openServers,
                Browse = browse,
                ConfigFilePath = configurationStore.FilePath
            };

            return model;
        }

        private IReadOnlyList<int> ServersWithErrors(int serverCount)
        {
            List<int> indexes = [];

            for (int s = 0; s < serverCount; s++)
            {
                string prefix = $"{EnvironmentPrefix}.Servers[{s}]";
                bool hasErrors = ModelState.Any(entry =>
                    entry.Key.StartsWith(prefix, StringComparison.Ordinal)
                    && entry.Value?.ValidationState == ModelValidationState.Invalid);
                if (hasErrors)
                {
                    indexes.Add(s);
                }
            }

            return indexes;
        }

        private async Task ValidateEnvironmentAsync(EnvironmentEditForm form)
        {
            EnvironmentForm environment = form.Environment;
            string name = environment.Name.Trim();
            GroupConfiguration? targetGroup = FindGroup(configurationStore.Current.Groups, form.Group);

            if (targetGroup is null)
            {
                ModelState.AddModelError($"{EditorPrefix}.{nameof(EnvironmentEditForm.Group)}", await _text.GroupMissingAsync(name: form.Group));
            }

            bool isSameEnvironment = SameName(form.Group, form.OriginalGroup) && SameName(name, form.OriginalName);
            bool nameTaken = !string.IsNullOrEmpty(name)
                && targetGroup is not null
                && !isSameEnvironment
                && FindEnvironment(targetGroup, name) is not null;
            if (nameTaken)
            {
                ModelState.AddModelError($"{EnvironmentPrefix}.Name", await _text.EnvironmentExistsAsync(group: targetGroup!.Name, name: name));
            }

            HashSet<string> serverKeys = new(StringComparer.OrdinalIgnoreCase);

            for (int s = 0; s < environment.Servers.Count; s++)
            {
                ServerForm server = environment.Servers[s];
                string serverKey = $"{server.HostName.Trim()}:{server.Port}";
                if (!string.IsNullOrWhiteSpace(server.HostName) && !serverKeys.Add(serverKey))
                {
                    ModelState.AddModelError($"{EnvironmentPrefix}.Servers[{s}].HostName", await _text.ServerDuplicateAsync(server: serverKey));
                }

                HashSet<string> databaseNames = new(StringComparer.OrdinalIgnoreCase);

                for (int d = 0; d < server.Databases.Count; d++)
                {
                    DatabaseForm database = server.Databases[d];
                    if (!string.IsNullOrWhiteSpace(database.Name) && !databaseNames.Add(database.Name.Trim()))
                    {
                        ModelState.AddModelError($"{EnvironmentPrefix}.Servers[{s}].Databases[{d}].Name", await _text.DatabaseDuplicateAsync(name: database.Name.Trim()));
                    }
                }
            }
        }

        /// <summary>
        /// Removes the environment <paramref name="originalName"/> from <paramref name="originalGroup"/> (if any) and
        /// puts <paramref name="environment"/> into <paramref name="targetGroup"/> (if any). Within the same group
        /// the environment keeps its position. Both null targets = delete.
        /// </summary>
        private static SqlThunderstormConfiguration MoveEnvironment(
            SqlThunderstormConfiguration current,
            string? originalGroup,
            string? originalName,
            string? targetGroup,
            EnvironmentConfiguration? environment)
        {
            GroupConfiguration[] groups = current.Groups.Select(group =>
            {
                bool isOriginal = originalName is not null && SameName(group.Name, originalGroup);
                bool isTarget = environment is not null && SameName(group.Name, targetGroup);
                bool replacedInPlace = isOriginal && isTarget && FindEnvironment(group, originalName!) is not null;

                EnvironmentConfiguration[] environments = replacedInPlace
                    ? group.Environments.Select(e => SameName(e.Name, originalName) ? environment! : e).ToArray()
                    : group.Environments.Where(e => !(isOriginal && SameName(e.Name, originalName))).ToArray();

                if (isTarget && !replacedInPlace)
                {
                    environments = [.. environments, environment!];
                }

                return new GroupConfiguration { Name = group.Name, Environments = environments };
            }).ToArray();

            return new SqlThunderstormConfiguration { Groups = groups, Users = current.Users };
        }

        private static IReadOnlyList<GroupSummary> FilterGroups(IReadOnlyList<GroupConfiguration> groups, string? filter)
        {
            string? term = string.IsNullOrWhiteSpace(filter) ? null : filter.Trim();

            List<GroupSummary> result = [];
            foreach (GroupConfiguration group in groups)
            {
                bool groupMatches = term is null || group.Name.Contains(term, StringComparison.OrdinalIgnoreCase);
                List<EnvironmentConfiguration> environments = groupMatches
                    ? [.. group.Environments]
                    : group.Environments.Where(e => Matches(e, term!)).ToList();

                if (groupMatches || environments.Count > 0)
                {
                    result.Add(new GroupSummary
                    {
                        Name = group.Name,
                        TotalEnvironmentCount = group.Environments.Length,
                        Engines = DatabaseEngineDisplay.EnginesOf(group.Environments.SelectMany(e => e.Servers)),
                        Environments = environments.Select(e => new EnvironmentSummary
                        {
                            Name = e.Name,
                            ServerCount = e.Servers.Length,
                            DatabaseCount = e.Servers.Sum(s => s.Databases.Length),
                            Engines = DatabaseEngineDisplay.EnginesOf(e.Servers)
                        }).ToList()
                    });
                }
            }

            return result;
        }

        private static GroupConfiguration? FirstVisibleGroup(IReadOnlyList<GroupConfiguration> groups, string? filter)
        {
            string? firstName = FilterGroups(groups, filter).FirstOrDefault()?.Name;

            return firstName is null ? null : FindGroup(groups, firstName);
        }

        private static bool Matches(EnvironmentConfiguration environment, string filter)
        {
            bool matches = environment.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)
                || environment.Servers.Any(s =>
                    s.HostName.Contains(filter, StringComparison.OrdinalIgnoreCase)
                    || s.Databases.Any(d => d.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)));

            return matches;
        }

        private static GroupConfiguration? FindGroup(IReadOnlyList<GroupConfiguration> groups, string name)
        {
            return groups.FirstOrDefault(g => SameName(g.Name, name));
        }

        private static EnvironmentConfiguration? FindEnvironment(GroupConfiguration group, string name)
        {
            return group.Environments.FirstOrDefault(e => SameName(e.Name, name));
        }

        private static bool SameName(string? left, string? right)
        {
            return string.Equals(left?.Trim(), right?.Trim(), StringComparison.OrdinalIgnoreCase);
        }

        private static ServerForm NewServer()
        {
            return new ServerForm
            {
                Engine = DatabaseEngine.SqlServer,
                HostName = "",
                Port = DefaultSqlServerPort,
                DefaultUserName = null,
                DefaultPassword = null,
                DefaultPasswordToken = null,
                ClearDefaultPassword = false,
                ServiceName = null,
                Databases = [NewDatabase()]
            };
        }

        private static DatabaseForm NewDatabase()
        {
            return ServerDatabaseSelection.NewDatabase("");
        }

        private static IReadOnlyList<T> UpdateAt<T>(IReadOnlyList<T> items, int index, Func<T, T> update)
        {
            return items.Select((item, i) => i == index ? update(item) : item).ToList();
        }

        private static IReadOnlyList<T> RemoveAt<T>(IReadOnlyList<T> items, int index)
        {
            return items.Where((_, i) => i != index).ToList();
        }
    }
}
