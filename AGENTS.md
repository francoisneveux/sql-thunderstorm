# AGENTS.md

This file provides guidance to AI coding agents working with code in this repository.

## Project Overview

SQL Thunderstorm is a .NET 10.0 solution for executing SQL queries across multiple databases concurrently (SQL Server, ClickHouse, PostgreSQL, MySQL and Oracle). The application follows Clean Architecture principles with clear separation between domain logic, infrastructure implementations, and web presentation.

## Solution Structure

The solution consists of 13 projects organized by architectural layer:

- **SqlThunderstorm.Domain** - Core domain entities, interfaces, and business logic (no external dependencies)
- **SqlThunderstorm.Infrastructure.SQLServer** - SQL Server `ISqlEngine` using Microsoft.Data.SqlClient (depends on Domain)
- **SqlThunderstorm.Infrastructure.ClickHouse** - ClickHouse `ISqlEngine` using ClickHouse.Driver (depends on Domain)
- **SqlThunderstorm.Infrastructure.PostgreSql** - PostgreSQL `ISqlEngine` using Npgsql (depends on Domain)
- **SqlThunderstorm.Infrastructure.MySql** - MySQL/MariaDB `ISqlEngine` using MySqlConnector (depends on Domain)
- **SqlThunderstorm.Infrastructure.Oracle** - Oracle `ISqlEngine` using the managed ODP.NET `Oracle.ManagedDataAccess.Core` (depends on Domain)
- **SqlThunderstorm.Web** - ASP.NET Core MVC web application with API controllers (entry point)
- **SqlThunderstorm.Infrastructure.SQLServer.Test** / **SqlThunderstorm.Infrastructure.ClickHouse.Test** / **SqlThunderstorm.Infrastructure.PostgreSql.Test** / **SqlThunderstorm.Infrastructure.MySql.Test** / **SqlThunderstorm.Infrastructure.Oracle.Test** - xUnit test projects for the engines
- **SqlThunderstorm.Web.Test** - xUnit unit tests of Web logic (`ServerDatabaseSelection`, `SettingsFormMapper`)

### Web Project Organization

The Web project follows a clean separation of concerns:

**Controllers (organized by use case):**
- `HomeController` - MVC controller for serving views (Index, Error)
- `AccountController` - Login/Logout/AccessDenied (`/Account/Login`, `[AllowAnonymous]`)
- `SettingsController` / `UsersController` - Settings menu of the header: environments (`/Settings`) and login accounts (`/Users`)
- `EnvironmentsController` - API controller for environment configuration (`/api/environments`)
- `QueryExecutionController` - API controller for SQL query execution (`/api/queryexecution`)

**Models:**
- `Models/Configuration/` - Editable configuration (`SqlThunderstormConfiguration`, `GroupConfiguration`, `EnvironmentConfiguration`, `ServerConfiguration`, `DatabaseConfiguration`, `UserConfiguration`, `AuthRole`), Options classes binding appsettings.json (`AuthOptions`, `HistoryOptions`) and `DatabaseEngineDisplay`
- `Models/History/` - Stored executions (`ExecutionRecord`, `ExecutedScript`, `ExecutionSummary`, `ExecutionStatus`, `PurgeResult`) and the History view models
- `Models/Passkeys/` - Passkeys of an account in Settings > Users (`PasskeyAddForm`, `PasskeySummary`, `PasskeyRegistrationStatus`)
- `Models/Account/` - Login and accounts (`LoginForm`, `PasskeyLoginForm`, `PasskeyLimits`, `AppUser`, `LoginStatus`, `LoginResult`, `UserAccountError`, `AccountRequirement`)
- `Models/QueryExecution/` - Request DTOs for API endpoints
- `Models/ErrorViewModel.cs` - View model for error page

## Key Architectural Patterns

### Domain Layer
- Uses immutable entities with `required` and `init` properties (e.g., `Server`, `Database`, `DataResult`)
- Domain services defined as interfaces (e.g., `ISqlService`)
- Event-driven pattern using custom EventArgs for result notifications (`OnResultReceivedEventArgs`)
- `SqlService` (Domain, implements `ISqlService`) runs a script on several databases in parallel (`Task.WhenAll`) and routes each database to the `ISqlEngine` of its server's `Server.Engine` (`DatabaseEngine` enum); a database whose engine has no registered `ISqlEngine` gets an error result instead of failing the run

### Infrastructure Layer (one project per DBMS)
- `SqlServerEngine` (`SqlThunderstorm.Infrastructure.SQLServer`) implements `ISqlEngine` for `DatabaseEngine.SqlServer` with Microsoft.Data.SqlClient (`SqlDataReader`, every result set kept, even empty)
- Connection strings built dynamically with fallback from database-specific to server-default credentials
- An `ISqlEngine` reports connection/SQL errors in `DataResult.ErrorMessage` (never throws except on cancellation) so the other databases keep executing
- `ISqlEngine.ListDatabasesAsync(server, serviceName)` lists the user databases of a server with its **default** credentials, sorted, system databases excluded ("Browse" of the Settings page, through `ISqlService.ListDatabasesAsync`); errors go to `DatabaseListResult.ErrorMessage`, never thrown; connection timeout 10 s. SQL Server: `sys.databases` with `database_id > 4` (from `master`). ClickHouse: `system.databases` without `system`/`INFORMATION_SCHEMA`/`information_schema`. PostgreSQL: `pg_database` without templates and `datallowconn = false` (connected to `postgres`). MySQL: `SHOW DATABASES` without `information_schema`, `mysql`, `performance_schema`, `sys` (`MySqlEngine.IsSystemSchema`). Oracle: needs `serviceName` (a connection needs a service); lists the schemas of `all_users` with `oracle_maintained = 'N'` as `SERVICE/SCHEMA` (`OracleTarget.Format`)
- `ClickHouseEngine` (`SqlThunderstorm.Infrastructure.ClickHouse`) implements `ISqlEngine` for `DatabaseEngine.ClickHouse` with the official `ClickHouse.Driver` (HTTP interface; port 8443 or 443 = HTTPS, any other = HTTP, default user `default`):
  - ClickHouse runs **one statement per query**: `ClickHouseScriptSplitter` splits the script on `;` (ignoring strings, quoted identifiers, `--`/`#`/`/* */` comments) and the statements run in order on one connection; the first failing one stops the script (`Statement N: …` when there are several)
  - `ClickHouseValueConverter` makes values serializable everywhere (SignalR, history, exports): big integers (`Int128`, `UInt256`…) and IPs → text, `Array`/`Tuple`/`Map`/JSON → JSON string (`Array(UInt8)` included, read as `byte[]`)
  - `RecordsAffected` = `written_rows` of the query stats (INSERTs only; mutations are asynchronous and DDL writes nothing, so 0 → null)
  - Cancellation: every statement has a `query_id`; on cancel `KILL QUERY … ASYNC` is sent on a new connection (closing the HTTP request does not reliably stop the query server-side), and the error is rethrown as `OperationCanceledException`
- `PostgreSqlEngine` (`SqlThunderstorm.Infrastructure.PostgreSql`) implements `ISqlEngine` for `DatabaseEngine.PostgreSql` with Npgsql (default port 5432, default user `postgres`, Npgsql's default SSL mode `Prefer`):
  - The whole script is **one command**: Npgsql splits the statements (dollar quotes included) and PostgreSQL runs them in **one implicit transaction**, like pgAdmin: a failing statement rolls the previous ones back, and `VACUUM`, `CREATE DATABASE`, `CREATE INDEX CONCURRENTLY` must be run alone
  - `PostgreSqlValueConverter`: arrays/`hstore` → JSON string, `bytea` → `\x…` hex, bit strings → `0101`, `inet`/ranges/geometric types → their text, NaN/Infinity → text (JSON has none). Values .NET cannot hold are read as text: an `interval` with months (`1 year 2 mons 3 days 04:05:06`) and a `numeric` beyond `decimal` or NaN (exact text decoded from its binary format)
  - Unquoted identifiers are folded to lower case by PostgreSQL: result columns of `SELECT Id FROM Products` come back as `id`
  - `RecordsAffected` = Npgsql's `RecordsAffected` (INSERT/UPDATE/DELETE/MERGE, SELECT excluded; -1 → null). Cancellation is native (Npgsql sends a cancel request to the server)
- `MySqlEngine` (`SqlThunderstorm.Infrastructure.MySql`) implements `ISqlEngine` for `DatabaseEngine.MySql` with MySqlConnector (MySQL and MariaDB; default port 3306, default user `root`, SSL mode `Preferred`, `AllowPublicKeyRetrieval` on for `caching_sha2_password` without TLS):
  - The whole script is **one multi-statement command** run in **autocommit**, like MySQL Workbench: a failing statement stops the script but the previous ones stay committed. `DELIMITER` is a mysql CLI command and is not supported (a `CREATE PROCEDURE … BEGIN … END` works as is). User variables (`SET @x = 1; SELECT @x`) are allowed (`AllowUserVariables`)
  - `MySqlValueConverter`: binary values (BLOB, BINARY, `x'…'`, GEOMETRY, `UUID_TO_BIN`) → `0x…` hex, zero/partial DATETIME (`0000-00-00`, read through `AllowZeroDateTime`) → its text, a DECIMAL beyond `decimal` (up to 65 digits) → exact text. JSON columns come back as text, `TINYINT(1)` as bool (MySqlConnector default)
  - `RecordsAffected` = MySqlConnector's `RecordsAffected` (INSERT/UPDATE/DELETE, rows matched for UPDATE; -1 → null). Cancellation is native (MySqlConnector sends `KILL QUERY`); a killed `SLEEP()` returns 1 instead of failing, so the engine rethrows the cancellation after reading
- `OracleEngine` (`SqlThunderstorm.Infrastructure.Oracle`) implements `ISqlEngine` for `DatabaseEngine.Oracle` with managed ODP.NET (no Oracle client; default port 1521, default user `system`):
  - The **database name** is a service name (EZConnect `host:port/SERVICE`, e.g. `FREEPDB1`) or `SERVICE/SCHEMA`: the schema becomes the session's current schema (`ALTER SESSION SET CURRENT_SCHEMA`; a plain name is folded to upper case, anything else quoted) for one-schema-per-tenant databases (`OracleTarget`)
  - Oracle runs **one statement per command**: `OracleScriptSplitter` splits like SQL*Plus / SQL Developer: a SQL statement ends at `;` (removed) or a line holding only `/`; a PL/SQL block (`BEGIN`, `DECLARE`, `CREATE [OR REPLACE] PROCEDURE|FUNCTION|PACKAGE|TRIGGER|TYPE…`, `WITH FUNCTION`) keeps its semicolons and ends at a `/` line or the end of the script. Strings (`'…'`, `q'[…]'`), quoted identifiers and comments are ignored. Statements run in order on one connection in **autocommit** (ODP.NET default): the first failing one stops the script (`Statement N: …`), the previous ones stay committed
  - Result sets: queries, and the implicit results of PL/SQL blocks (`DBMS_SQL.RETURN_RESULT`). Unquoted identifiers are upper case in Oracle: `SELECT Id FROM Products` returns the column `ID`; NUMBER comes back as `decimal`
  - `OracleValueConverter`: RAW/BLOB → hex like Oracle (`01FF`, no prefix), BINARY_FLOAT/DOUBLE NaN/Infinity → text, VECTOR → JSON array, CLOB/LONG read whole. Read by the engine: TIMESTAMP WITH TIME ZONE → `DateTimeOffset`, INTERVAL YEAR TO MONTH → its text (`+01-02`), a NUMBER beyond `decimal` (`1/3`, 38 digits) → exact text (`OracleDecimal`)
  - `RecordsAffected` = sum of the DML statements' rows (INSERT/UPDATE/DELETE/MERGE; queries, DDL and PL/SQL blocks report -1, ignored; none → null). Cancellation: `OracleCommand.Cancel()` on the token, ORA-01013 rethrown as `OperationCanceledException` (a running query stops at once; `DBMS_SESSION.SLEEP` only notices it when the sleep is over)
  - **No connection pooling** (`Pooling=false`): ODP.NET does not reset a pooled session, so `ALTER SESSION` (current schema, NLS), package state and temporary data would leak from one run into the next, possibly on another database

### Licenses page
- `/Home/Licenses` shows `ThirdPartyLicenses` (`Services/ThirdPartyLicenses.cs`): `DirectPackages` = every NuGet `PackageReference` of the shipped projects (Web, Domain, Infrastructure.*) with its exact version and license, `ClientLibraries` = the browser libraries. **Adding, removing or upgrading a package means updating that list**: `ThirdPartyLicensesTests` compares it with the `.csproj` files and fails otherwise (build-only packages go to `BuildTooling`)

### Adding a DBMS
1. Add a value to `DatabaseEngine` (Domain), its label in `DatabaseEngineDisplay` (Web) and its 16×16 logo `wwwroot/img/engines/<engine lowercase>.svg` (shown in the execute modal next to each group and environment)
2. Create `SqlThunderstorm.Infrastructure.<Engine>` (references Domain only) with an `ISqlEngine` implementation (`ExecuteAsync` and `ListDatabasesAsync`), plus its test project (add both to `SqlThunderstorm.sln`)
3. Reference it from Web, register it in `Program.cs` (`builder.Services.AddSingleton<ISqlEngine, XxxEngine>()`) and add its `.csproj` COPY line to `SqlThunderstorm.Web/Dockerfile`
4. Add its default port to the port field tooltip (`Views/Settings/Index.cshtml`)
- The engine is chosen **per server** (`ServerConfiguration.Engine`, saved as a string in `sqlthunderstorm.config.json`, absent = `SqlServer`), edited with the ENGINE select of the Settings page. Nothing else changes: hub, history, results and exports are engine-agnostic

### Translations (English / French)
- **I18Next.Net** (`I18Next.Net`, `I18Next.Net.Extensions`) with **I18Next.Net.Generators** (build only). **One file (i18next namespace) per page**: `SqlThunderstorm.Web/locales/<code>/<page>.json` = `home`, `history` (+ its execution detail), `settings`, `users`, `account`, `licenses`, `error`, plus `common` (layout, shared buttons, modals; default namespace) and `results` (results panel shared by Home and History). i18next JSON v4 (`{{placeholder}}`, plurals suffixed with the CLDR category of the count: `key_one`/`key_other` in English, plus `key_many` in French for round millions, "1000000 de lignes", else it falls back to English), **English is the source**
- The generator produces the typed class `Translations` (`Localization/Translations.cs`): `await i18N.Home().ExecuteAsync()` (and the sync `Execute()`), `i18N.Common().Layout.HomeAsync()`, a parameter per placeholder, `int count` for a plural (so `{{count}}` is reserved to plurals), `language:` to force one; `Translations.Keys.Settings.Validation.HostRequired` (`"settings:validation.hostRequired"`) where a constant is needed. A key and a group cannot share a name in one file
- **Everything is checked at compile time**: `WarningsAsErrors` I18N001-005/010 in the Web `.csproj` (a key missing in French, an unknown placeholder, an invalid file fail the build), Razor views compiled at build call the generated methods (an unknown key does not compile). Never pass a string key to `T()`/`IViewLocalizer`
- **Views**: `@inject II18Next I18N` in `_ViewImports` (`II18Next i18N` as parameter in C#); a local `Translations.HomeNamespace home = I18N.Home();` at the top of a view. **Async overloads** wherever the context is async: `@await home.ExecuteAsync()` in views, `await _text.GroupSavedAsync(name: …)` in controllers and services; the sync ones only where nothing can be awaited (validation attributes, `IValidatableObject`, the hub's result event, synchronous archive parsing). **Plain sentences only**: no HTML in the JSON and no markup inside a translated sentence (names in quotes, a formatted value next to the sentence, a count filled by the JS = the whole sentence in the `client` node, e.g. `deletePrompt`). No `IViewLocalizer`, no HTML interpolator (Razor encodes)
- **No text in JavaScript**: the texts `sqlthunderstorm.js` shows are the `client` node of the page's file, rendered by the page as `<script type="application/json" data-role="i18n">@Json.Serialize(await home.Client.ToObjectAsync())</script>` (Home, History, `_ResultsPanel` for `results`). `message(name, values)` fills its `{{placeholders}}` (kept by the interpolator's `MissingValueHandler` when no value is given), `quantity(count, 'rowNoun')` picks the form of the CLDR category of the count (`Intl.PluralRules` of `<html lang>`: `rowNoun_one`, `rowNoun_many`…), else `rowNoun_other`. The URLs the JS needs are on `<body>` (`data-home-url`, `data-execution-url`, with the language prefix). A new JS text = a key in the `client` node of its page
- **Validation attributes**: `ErrorMessage = Translations.Keys.<Page>.Validation.Xxx`, translated by I18Next's `IStringLocalizer` (`AddDataAnnotationsLocalization`). Messages built in code (controllers, `SqlScriptImporter`, `DatabaseBrowser`, `PurgeHistoryForm`, hub) use `II18Next` too
- **Language choice: localStorage `sqlthunderstorm.lang` only (no cookie)**, flag menu at the right end of the header (`_Layout`, flags `wwwroot/img/flags/<code>.svg`, English = UK/US, `initLanguageMenu()`). The server learns it from the **URL prefix**: route `{culture}/{controller}/{action}` (`AppLanguages`, `LocalizationSetup`), so links and redirects keep it. The `_Layout` head script redirects a page whose prefix differs from the saved choice (none saved: browser language, else English); `/` without prefix is served in English then redirected. API calls send `Accept-Language`, the SignalR hub URL carries `?culture=` (the hub passes `language:` explicitly, results are mapped on other threads). Request culture providers: route, query string, `Accept-Language` (`UseAppLocalization`, after `UseRouting`). Humanizer follows the request culture
- Another language = a folder `locales/<code>/` with every file, an entry in `AppLanguages.All` and a flag. Another page = a `locales/<code>/<page>.json` in every language. Not translated: logs, database error messages, result column names, the API-only `QueryExecutionController`

### Client-Side File Management
- SQL query files are stored **entirely in the browser** via localStorage (key `sqlthunderstorm.files`: `{ order: string[], files: Record<string, string> }`)
- There is **no server-side file storage**: no file controller, no `SqlFiles/` directory, no persistence layer
- `sqlthunderstorm.js` handles create, read, update, delete and reorder directly against localStorage
- **Import** button → `importModal`: local `.sql`/`.zip`/`.7z` files or a URL, plus a checkbox to keep only the `*.sql` at the root of an archive. `ScriptImportController` (`POST /api/scriptimport/files` multipart, `/url` JSON) calls `SqlScriptImporter`, which extracts the archives (**SharpCompress** for both zip and 7z: fully managed, no native library on Alpine) and downloads **server-side** (no CORS), then returns `{ scripts: [{name, content}], skipped }`; the browser stores them (same name = replaced, open tab refreshed). Nothing is kept on the server
  - An archive (zip or 7z, recognised by extension for local files, by signature for a download) gives its `.sql` entries sorted by path (`__MACOSX/` ignored; a 7z, often solid, is decompressed once in order, a zip entry by entry); a password-protected archive is refused; a script in a folder is named after it (`migrations/001.sql` → `migrations_001.sql`), invalid characters → `_`, duplicates get `-2`… Limits: 20 MB per file/download and in total (decompressed size checked while reading, not trusted from the header), 500 scripts
  - URL: http/https only, 60 s timeout, 5 redirections; an HTML page is refused; link-local addresses (169.254.0.0/16, fe80::/10: cloud metadata) are refused after DNS resolution (`SqlScriptImporter.ConnectAsync`), private addresses are allowed (intranet)
- **Resizable side panels** (scripts panel of Home `#files-panel`, sidebars of History `#history-panel` and Settings `#settings-panel`), one shared mechanism: the partial `Views/Shared/_PanelResizer.cshtml` (`PanelResizerViewModel`: `Name`, `Label`) rendered right after the panel `#<Name>-panel` draws the handle (`data-role="panel-resizer"`, `data-panel="<Name>"`); `initPanelResizers()` in `sqlthunderstorm.js` wires every handle (drag, arrow keys, Shift = bigger steps, double-click = CSS default). The width is the document CSS variable `--qs-panel-width-<Name>`, saved in localStorage `sqlthunderstorm.panelWidth.<Name>` and applied before the first paint by the `_Layout` head script (every `sqlthunderstorm.panelWidth.*` key, no list to maintain). Another resizable panel = an `id` `<name>-panel` on it, the CSS `flex: 0 0 clamp(200px, var(--qs-panel-width-<name>, <default>), 60vw); min-width: 0` in `sqlthunderstorm-theme.css`, and the partial after it
- Editor content is **autosaved** (no Save button): 500 ms after the last change, and immediately on tab close, before an execution and on `pagehide`. New files get the first free name (`query.sql`, `query2.sql`…)

### Editable Configuration (Settings page)
- Hierarchy: **group** (one kind of database, e.g. Billing) → environment → server → database. Environment names are unique within a group, not globally
- Execute opens `executeModal` (Home/Index.cshtml): pick one group (radio) then its environments (checkboxes); the hub's `ExecuteQuery(group, environments, query, source)` and `DatabaseResolver.Resolve(group, environments)` take the group
- Environments/servers/databases are edited at `/Settings` (`SettingsController`): master-detail, the sidebar lists environments (GET filter `?q=`), the main pane edits and saves one environment at a time (`?env=`). Server-rendered; add/remove server/database post the form to dedicated actions, no JS
- **Browse** (per server, next to `+ Database`): posts the whole form to `BrowseDatabases?server=N`, which lists the server's databases with the credentials **of the form** (`SettingsFormMapper.ToServer`: the typed password even before Save, else the stored one, none if "clear" is ticked; per-database credentials are not used) and re-renders it with the `browseDatabasesModal` (`SettingsViewModel.Browse`), rendered inside the environment form and opened on load by `initBrowseDatabases()` in `sqlthunderstorm.js`: one database per line (checkbox), a filter field (client-side, on `data-name`; Enter is blocked so it does not Save). Databases already listed on that server (trimmed, case-insensitive) are checked and disabled. "Add selected" posts to `AddDatabases?server=N`, which appends the ticked ones (`selected`) with the server credentials and drops the blank placeholder row of a new server (`ServerDatabaseSelection`); Close just dismisses the modal. A connection error or a 30 s timeout is shown in the modal (`DatabaseBrowser`, scoped service). Manual `+ Database` is unchanged
- Oracle: Browse needs a **service**: the `ServiceName` field (`ServerForm.ServiceName`, not saved) appears next to Browse only while the ENGINE select is on Oracle (CSS `:has()`), prefilled with the service of the server's first database (`ServerDatabaseSelection.DefaultServiceName`); the schemas found are offered as `SERVICE/SCHEMA`
- `ISqlThunderstormConfigurationStore.UpdateAsync` applies a change under a lock, so saving one environment never overwrites another
- `ISqlThunderstormConfigurationStore` (`JsonSqlThunderstormConfigurationStore`, singleton) owns the configuration: JSON file `data/sqlthunderstorm.config.json` under the content root (override with `SqlThunderstorm:ConfigPath`), seeded on first start from the `SqlThunderstorm` config section, which is ignored afterwards
- Its models (`SqlThunderstormConfiguration` → `GroupConfiguration` → `EnvironmentConfiguration` → `ServerConfiguration` → `DatabaseConfiguration`) are immutable: **`required init` on every property, no default value**. The file is read strictly: the store's `JsonSerializerOptions` enforce `required` and `RespectNullableAnnotations`, except that a **nullable** property (`string?`, `DateTimeOffset?`…: `JsonPropertyInfo.IsSetNullable`, modifier `NullableIsOptional`) may be left out and is then `null` (null values are not written, `WhenWritingNull`). Only `Users` has a default value (`[]`, not `required`): a file written before the accounts existed has none. Any other missing property, or a `null` where the type has none (a list), makes the file invalid (`InvalidOperationException` naming the file at startup), never a default. The seed binds `SqlThunderstorm:Groups` with the reflection `ConfigurationBinder` (which ignores `required` and sets `init`): a configured server lists its `Databases`; a missing `Engine` is `SqlServer` (value 0 of `DatabaseEngine`). **No completion step, no migration** besides `Users`: nothing else fills what a file leaves out; a new property = `required init` too, written by the application
- Passwords are stored encrypted with Data Protection (`enc:` prefix) and never sent to the browser (the form carries an encrypted token; empty field = unchanged)
- Docker: `/app/data` and `/home/app/.aspnet/DataProtection-Keys` are named volumes in `docker-compose.yml` so the configuration survives redeploys (`docker compose down -v` deletes them)
- Read configuration via `ISqlThunderstormConfigurationStore.Current`, never `IOptions<SqlThunderstormConfiguration>`

### Execution History
- Every execution is stored server-side by `IExecutionHistoryStore` (`JsonExecutionHistoryStore`, singleton): one JSON file per Execute click in `data/history/` (override with `SqlThunderstorm:History:Path`), named `yyyyMMddHHmmssfff-xxxxxxxx.json` (UTC start time + random suffix)
- One execution (`ExecutionRecord`) = one `BeginExecution` on the hub; each `ExecuteQuery` call appends an `ExecutedScript` (source file, query, status Completed/Stopped/Failed, all `QueryResult`s). `POST /api/queryexecution/execute` stores one execution with source `(api)`
- `ExecutionRecord.ExecutedBy` = name of the signed-in account that ran it (hub `Context.User`, API `User`), null while the application is public; not `required`, so older files still load. Shown in the History sidebar and detail only while accounts exist (`AuthState.IsEnabled`), and searched by the sidebar filter
- Retention: `SqlThunderstorm:History:RetentionDays` in `appsettings.json` (default 7). `HistoryPurgeService` deletes expired files at startup and every 15 minutes; expired entries are also hidden from reads
- The History sidebar shows the disk space used by all executions, the detail the size of one execution (`ExecutionSummary.SizeBytes`, file length)
- Purge button next to the size → `purgeModal`: everything, or executions older than N days (1 to the retention), posted to `HistoryController.Purge` (`PurgeHistoryForm`, antiforgery) → `IExecutionHistoryStore.PurgeAsync`; the result is shown once via TempData
- `/History` (`HistoryController`): master-detail like Settings (sidebar `?q=` filter on group/env/file/query text). Clicking an execution loads the `_Execution` partial by AJAX (`/History/Execution?id=`, `pushState`); the partial embeds the results as JSON (`data-role="history-results"`), rendered by the same JS engine as Home: GROUPED/DETAIL modes, file and result-set tabs, CSV/JSON/XLSX/COPY exports (`Views/Shared/_ResultsPanel.cshtml`, shared with Home)
- "Open in editor" (whole execution, or one script) **replaces every script** of the editor (localStorage) with the execution's scripts, after `restoreConfirmModal` when the editor has scripts, then opens Home with them in tabs and the execute modal preset to the execution's group/environments (handoff through `sessionStorage` key `sqlthunderstorm.restore`)
- Dates are rendered server-side in the browser's time zone: the `_Layout` head script writes the IANA zone (`Intl…timeZone`) to the `sqlthunderstorm.tz` cookie, read by `ClientTimeZone.From(Request)` (no cookie yet → UTC, labelled). The Docker image needs `tzdata` (Alpine) for IANA ids

### Authentication (accounts managed in Settings > Users)
- ASP.NET Core **cookie** authentication with **ASP.NET Core Identity** (`AddIdentityCore`, no database, no Identity UI, no Identity sign-in cookie: only its passkey state cookie, see Passkeys). The **accounts are editable configuration**: `SqlThunderstormConfiguration.Users` (`UserConfiguration`: `Id`, `Username`, `PasswordHash`, `SecurityStamp`, `ConcurrencyStamp`, `Role`, `AccessFailedCount`, `LockoutEnd`, `Passkeys`) in `sqlthunderstorm.config.json`, edited at `/Users` (`UsersController`, first link of the Settings menu of the header, `_Layout`). **Never seeded** from `appsettings`/environment variables (the store's `Seed` forces `Users = []`). `SqlThunderstorm:Auth` holds `SessionHours` (`AuthOptions`, sliding, default 12), `PasswordPolicy` (Identity `PasswordOptions`) and `Lockout` (Identity `LockoutOptions`)
- **Everything account-related is Identity's** (`AccountServices.AddAccounts`: `AddIdentityCore<AppUser>().AddUserStore<JsonUserStore>().AddSignInManager().AddDefaultTokenProviders()`, part of the shared framework: no NuGet). **No hand-written crypto, no custom validator.** `JsonUserStore` (`IUserPasswordStore`, `IUserSecurityStampStore`, `IUserLockoutStore`) is the only adapter; like Identity's EF store it checks the **concurrency stamp** (`UserConfiguration.ConcurrencyStamp`, renewed on every save: a write from a stale copy fails with `ConcurrencyFailure`) and name uniqueness inside the store lock; it maps Identity's mutable working copy `AppUser` (`IdentityUser` + `Role`, mutable by Identity's design) to the stored `UserConfiguration`. `UserManager<AppUser>` creates, edits (`UpdateAsync`), resets passwords (`GeneratePasswordResetTokenAsync` + `ResetPasswordAsync`: new security stamp) and deletes; `LoginValidator.ValidateAsync` uses `SignInManager.CheckPasswordSignInAsync(lockoutOnFailure: true)` (rehash, failure count, lockout; the checks of one account are serialized by a per-account gate and each re-reads the account, so parallel failures all count; an unknown name is verified against a dummy hash, but a known name still differs: it saves the failure count, and only a known name can be locked out) and returns a `LoginResult` (`LoginStatus`). The hash is stored as is (not `enc:`)
- **No account = the application is public**; as soon as one exists the login applies, decided **on every request** (no restart): `AuthState.IsEnabled` (= `Users.Length > 0`) and `AccountRequirement` (+ `AccountRequirementHandler`): the **fallback policy** is `AccountRequirement { AdminOnly = false }` (public, or a signed-in user), `AuthPolicies.Settings` is `AdminOnly = true` (public, or role `Admin`). `SqlThunderstormConfiguration` is a record: change one part with `current with { Groups = … }`, never `new` (it would drop the accounts). Authentication and `UseAuthentication()` are always registered. Only `AccountController` and `HomeController.Error` are `[AllowAnonymous]`; static files are served before authorization (the login page needs the CSS). A new controller is protected automatically; `/Account/Login` redirects to Home while public
- Rules: names unique (Identity `UserValidator`, normalized upper case, re-checked under the store lock), any character allowed (`AllowedUserNameCharacters = ""`); **password policy** = Identity `PasswordValidator`: code defaults (`AccountServices`) NIST SP 800-63B (`RequiredLength` 12, `RequiredUniqueChars` 4, no digit/upper/lower/symbol rule, no expiry), overridden by `SqlThunderstorm:Auth:PasswordPolicy` of `appsettings.json`, which turns **complexity on** (`RequireDigit`, `RequireLowercase`, `RequireUppercase`, `RequireNonAlphanumeric`; the password hint of Settings > Users follows, `UsersViewModel.PasswordComplexity`); it applies when a password is typed (existing hashes keep working); the form only bounds the input (256) and has it typed twice (`UserEditForm.PasswordConfirmation`, `[Compare]`). **Lockout** 15 min after 5 failures (`SqlThunderstorm:Auth:Lockout`: `MaxFailedAccessAttempts`, `DefaultLockoutTimeSpan`; lockout is always enabled per account); saving an account in Settings > Users lifts it. A rehash (`SuccessRehashNeeded`) renews the security stamp, so it signs out the user's other sessions. `UsersController.EditAsync` checks everything Identity and the Admin rule can refuse (user validators, password validators, `CheckAdmins`) before the first save; an admin saving their own account is signed in again (new stamp). The rule Identity does not know, **always an Admin** (`UserAccounts.CheckAdmins`: the first account is an Admin, the last Admin can be neither deleted nor demoted), is checked by `JsonUserStore` inside `ISqlThunderstormConfigurationStore.UpdateAsync` (under the store lock) and returned as an `IdentityError` whose `Code` is the `UserAccountError` name. `UsersController` maps every Identity error code to a translated message of `users.json` (`errors`) and a form field. Locked out of the app (forgotten Admin password) = remove `Users` from the JSON file by hand
- **Two roles** (`AuthRole` enum, stored as a role claim in the cookie): `Admin` can do everything; `User` runs queries, uses History and the API, but has **no access to Settings** (`SettingsController` and `UsersController` carry `[Authorize(Policy = AuthPolicies.Settings)]`). Views decide whether to show a Settings link with `IAuthorizationService.AuthorizeAsync(User, AuthPolicies.Settings)` (header, Home's "no group" message), never by testing the role themselves. A signed-in user without the role gets `/Account/AccessDenied` (403). No Admin account (file edited by hand) only logs a warning
- To reserve another page to admins, put the same policy (or a new one in `AuthPolicies`) on its controller/action and hide its links the same way
- **Sessions follow Settings > Users**: the cookie (`UserSession.CreatePrincipal`) carries the account id, name, role and Identity security stamp (claim `AspNet.Identity.SecurityStamp`); `OnValidatePrincipal` (`Program.ValidateSessionAsync` → `UserSession.FindUser`, by id) signs out a session whose account was deleted or whose stamp changed (new password), and reissues the cookie when the account was renamed or its role changed. An open SignalR connection is not re-authorized by HTTP: `AccountHubFilter` (hub filter) re-checks `UserSession.IsAllowed` on every hub call and aborts the connection otherwise
- **Passkeys** (WebAuthn), Identity's too (.NET 10, no NuGet): `JsonUserStore` also implements `IUserPasskeyStore` (passkeys on the working copy `AppUser.Passkeys`, saved with it; stored as `UserConfiguration.Passkeys` = `PasskeyConfiguration`, binary values in Base64Url). The ceremony state (challenge) is Identity's: `SignInManager.MakePasskey*OptionsAsync` / `PerformPasskeyAttestationAsync` / `PerformPasskeyAssertionAsync` keep it in the `IdentityConstants.TwoFactorUserIdScheme` cookie (`sqlthunderstorm.passkey`, 5 min, single use), registered by `AccountServices.AddPasskeyStateCookie()` since `AddIdentityCore` does not; `PasskeySignInAsync` is **not** used (it signs in with Identity's cookie): `LoginValidator.ValidatePasskeyAsync` verifies, refuses a locked-out account, saves the signature counter, then `AccountController.PasskeyLogin` opens our cookie (`UserSession.SignInAsync`). Options: `SqlThunderstorm:Auth:Passkey` (`IdentityPasskeyOptions`, user verification and resident key `required` by default; `ServerDomain` behind a proxy that changes the host). A missing/expired challenge (`InvalidOperationException`) is a failed result, not an error
  - Managed by an Admin in Settings > Users, for any account (no page of their own, nothing in the header; the role `User` cannot add one): `UsersController.PasskeyOptions` / `AddPasskey` / `DeletePasskey` over `PasskeyService` (`RegisterAsync` checks the credential was made for the edited account). The passkey is created on the Admin's current device (or a phone / security key). Its name is required (`PasskeyAddForm`, and `required` on the field so the browser refuses before the passkey is created). Removal (`PasskeyService.RemoveAsync`: passkey removed then **new security stamp**, so the account's sessions end; an Admin removing their own is signed in again). The password stays required: a passkey is an extra way in
  - Browser side: a form `data-role="passkey-form"` (`data-passkey="create"|"get"`, `data-options-url`) is handled by `initPasskeyForms()`: fetch the options (antiforgery header), `navigator.credentials.create/get` with `PublicKeyCredential.parse*OptionsFromJSON`, the credential JSON in the hidden `data-role="passkey-credential"` field, then a normal form post (server-rendered result). Texts: the `client` node of `account.json` / `passkeys.json`. The list (one delete modal per row) and the add form are the partial `Views/Users/_Passkeys.cshtml`. WebAuthn needs HTTPS or `localhost`
- Former settings `SqlThunderstorm:Auth:Enabled/Username/Password/Role/Users` are ignored, without any warning (the app is public until an Admin exists)
- Unauthenticated: pages redirect to `/Account/Login?ReturnUrl=…` (only local URLs are followed after login); `/api/*` and `/hubs/*` get **401** (403 for access denied), never a redirection
- Failed logins are logged with the remote IP and the `LoginStatus` (`LockedOut` shows `account.json` `lockedOut`). Logged values cannot forge a log line: the Serilog console template uses `{Message:j}` (`Program.cs`), which writes them as JSON strings (line breaks and control characters escaped); never `:l`
- Login form: `Models/Account/LoginForm` (antiforgery, `ModelState.IsValid` tested to redisplay errors, the typed password is never sent back). Logout is a POST (antiforgery) from the header, which shows the user name; with accounts, the header navigation is hidden on the login page
- Cookie `sqlthunderstorm.auth` (HttpOnly, SameSite=Lax, Secure when the request is HTTPS) protected by Data Protection: the persisted keys volume keeps users signed in across redeploys
- Docker: no authentication variable in `docker-compose.yml`; the accounts live in the `/app/data` volume with the rest of the configuration

### Dependency Flow
```
Web → Domain ← Infrastructure
```
Infrastructure depends on Domain. Web is the composition root and depends on both.

### Architecture Scope (deliberate choice)
- The Domain/Infrastructure boundary exists **only for SQL execution** (`ISqlService` / `ISqlEngine`): it is the one expected variation point (another database engine = a new `Infrastructure.*` project implementing `ISqlEngine`, see "Adding a DBMS")
- Everything else is **web application code and stays in `SqlThunderstorm.Web`**: file-based stores (`JsonSqlThunderstormConfigurationStore`, `JsonExecutionHistoryStore`), `DatabaseResolver`, `HistoryPurgeService`, history/settings models. This is intentional, not technical debt
- Do **not** add an Application layer, move the JSON stores to an Infrastructure project, or move history/configuration models into the `SqlThunderstorm.Domain` project unless a real need appears (a second SQL engine, a second front-end, a public API): they are models of the Web project (`Models/`)

## Common Development Commands

### Build
```bash
dotnet build SqlThunderstorm.sln
```

### Run Tests
```bash
# Run all tests
dotnet test --solution SqlThunderstorm.sln

# Run specific test project
dotnet test --project SqlThunderstorm.Infrastructure.SQLServer.Test/SqlThunderstorm.Infrastructure.SQLServer.Test.csproj
```

### Run Web Application
```bash
dotnet run --project SqlThunderstorm.Web/SqlThunderstorm.Web.csproj
```

### Docker Compose (development)
```bash
docker compose up -d
```
Starts the dev stack: the web app (`sql-thunderstorm-web`, built from the source by `docker-compose.override.yml` as the local image `sqlthunderstormweb`; `docker-compose.yml` alone runs the published `ghcr.io/francoisneveux/sql-thunderstorm:latest` without building) and 3 SQL Server instances (`sql-thunderstorm-sqlserver-test-1/2/3`, host ports 14330-14332). The entrypoint script `docker/sqlserver/init.sh` creates 9 `DbTest_*` databases (3 per server) and 3 `DbBilling_*` databases (1 per server), each with `dbo.Products` and `dbo.ServerInfo`. `appsettings.Development.json` seeds two groups over them: `Test` (DbTest_*) and `Billing` (DbBilling_*), each with `Dev` and `Dev2` environments.
It also starts a ClickHouse instance (`sql-thunderstorm-clickhouse-dev`, host port 18123, user `sqlthunderstorm`, password `CLICKHOUSE_PASSWORD` or the SQL Server dev default): `docker/clickhouse/init.sql` creates `DbAnalytics_One/Two` (same `Products`/`ServerInfo` shape) on an empty volume, seeded as the `Analytics` group (`Dev` environment). And a PostgreSQL instance (`sql-thunderstorm-postgresql-dev`, host port 15432, user `sqlthunderstorm`, password `POSTGRES_PASSWORD` or the same default): `docker/postgresql/init.sql` creates `DbCatalog_One/Two` (same shape, lower-case identifiers), seeded as the `Catalog` group (`Dev` environment). And a MySQL 8.4 instance (`sql-thunderstorm-mysql-dev`, host port 13306, user `sqlthunderstorm`, password `MYSQL_PASSWORD` or the same default, also the root password): `docker/mysql/init.sql` creates `DbInventory_One/Two` (same shape), seeded as the `Inventory` group (`Dev` environment). And an Oracle Database 23ai Free instance (`sql-thunderstorm-oracle-dev`, image `gvenzl/oracle-free:23-slim-faststart`, host port 11521, service `FREEPDB1`, user `sqlthunderstorm` (granted DBA), password `ORACLE_PASSWORD` or the same default, also the SYS/SYSTEM password): `docker/oracle/init.sql` creates the schemas `DBORDERS_ONE/TWO` (same shape, upper-case identifiers), seeded as the `Orders` group (`Dev` environment, databases `FREEPDB1/DBORDERS_ONE` and `FREEPDB1/DBORDERS_TWO`). Oracle needs ~2 GB of RAM and several minutes on its first start (copy of the prebuilt database into the volume). The seed only applies to a new configuration file: on an existing one, add the server in Settings.

### CI (GitHub Actions)
`.github/workflows/ci.yml` runs on pushes to every branch and manual runs. There is **no `pull_request` trigger**: the push run of a branch already shows its checks on its PR, and a second run per push would be a duplicate (pull requests from forks are therefore not built):
- `build`: restore + build of the solution in Release, without the databases, so a compilation error shows in a couple of minutes (in parallel with `test`)
- `test`: a **matrix, one job per engine in parallel** (`Test (SQL Server)`, `ClickHouse`, `PostgreSQL`, `MySQL`, `Oracle`, plus `Web` for `SqlThunderstorm.Web.Test`, no database), `fail-fast: false` so a failing engine does not cancel the others. Each job starts only its own dev databases of `docker-compose.override.yml` (`matrix.services`, same ports and default passwords, so the integration tests need no variable), builds its test project (`matrix.project`) in Release, waits for the containers to be healthy (SQL Server: also for the last database of each server, its healthcheck passes before `init.sh` has created the databases), then runs `dotnet test --project` on that project (TRX results written by `--report-xunit-trx`, uploaded as the `test-results-<id>` artifact). Only the Oracle job frees disk space first (`free-disk`: removes the runner's unused preinstalled toolchains and cached Docker images; the Oracle image is several GB)
- `version`: `mathieudutour/github-tag-action` computes the next version (dry run, see Versioning) and `docker/metadata-action` the image tags and OCI labels (both third-party actions pinned by commit SHA). On `main` it fails at once if that version is already on GHCR (a final version is never overwritten)
- `docker-image` (after `version`, `build` and `test`): builds `SqlThunderstorm.Web/Dockerfile` and, once the tests passed, pushes it to **GHCR** `ghcr.io/francoisneveux/sql-thunderstorm` with the workflow's `GITHUB_TOKEN` (no secret):
  - `main` → final version: `1.2.5`, `1.2`, `latest`
  - any other branch (or a manual run from it) → prerelease named after the branch: `1.2.5-feature-login.<run number>`, `feature-login` (latest image of that branch). `metadata-action` replaces the characters a Docker tag cannot hold (`/`…) with `-`
- `release-tag` (main only, after the image is pushed): creates the git tag `v<version>` on the commit with `github-tag-action` (`contents: write`), so the next run of `main` bumps from it
- A new engine = a new entry of the `test` matrix (`name`, `id`, `project`, `services`)

**Image retention** (`.github/workflows/ghcr-retention.yml`, every day at 03:17 UTC and manual runs with a `dry-run` input, checked by default): `snok/container-retention-policy` (pinned by commit SHA) deletes from GHCR the prereleases (`*.*.*-*`) older than 14 days, then the untagged versions older than 1 day (attestation manifests left by those deletions). **Final versions (`1.2.5`, `1.2`, `latest`) are never deleted.** The current image of each branch is kept (it also carries the branch tag, which the filter does not select); the last image of a deleted branch has to be deleted by hand on GitHub. The action never deletes the children (platform images, attestations) of an image it keeps. It runs with the workflow's `GITHUB_TOKEN`, which needs the **Admin** role on the package (Package settings → Manage Actions access → this repository)

### Versioning
- **The git tags `v<major>.<minor>.<patch>` are the source of truth**, created by the CI: do not delete them. No tag yet → bumped from `0.0.0`
- **The bump comes from the branch name** (step `Part to bump` of the `version` job, then `force_bump`: commit messages are ignored): a `major/*` branch → **major** (`v1.2.4` → `2.0.0`, for a breaking change), a `feature/*` branch → **minor** (`v1.2.4` → `1.3.0`), any other branch (`fix/…`, `hotfix/…`, `chore/…`) → **patch** (→ `1.2.5`). On `main` the branch is the head of the PR merged by the pushed commit (found with `gh api repos/…/commits/<sha>/pulls`, works for merge, squash and rebase); a direct push to `main` → patch. The same rule names the prereleases of a branch (`1.3.0-feature-login.42`)
- **Forcing the part** (exceptional: it republishes the commit already published by its push): run the CI manually (Actions → CI → Run workflow) with `bump` = `patch`, `minor` or `major`; `auto` (default) = from the branch name
- The Docker image is built with the build argument `VERSION` (→ `-p:Version`); the header shows the informational version (`AppVersion.Current`: `v1.2.5` or `v1.2.5-feature-login.42`, without the `+sha` build metadata). `VersionPrefix` in `Directory.Build.props` is only the version of a local build (`dotnet run`)

### Demo video
`demo/` holds the scripted demo (Playwright `record.js` + Python `detect.py`/`sound.py`) that produces `demo/sql-thunderstorm-demo.mp4`; see `demo/README.md`. The `.mp4` and the `.gif` preview (`preview.py`) are committed and shown at the top of `README.md`. Update `record.js` when a user-visible feature is added. Dependencies (`node_modules/`, `pylib/`) and intermediate files (`out/`) are git-ignored.

### Docker Build
**Line endings: CRLF for every file** (`.editorconfig` `end_of_line = crlf` for editors, `.gitattributes` `* text=auto eol=crlf` for checkouts; git stores LF). Only exception: `*.sh` are LF (`.editorconfig` and `.gitattributes`): they run in Linux containers, and a CRLF checkout (Windows, `core.autocrlf`) makes the image fail with `exec /app/entrypoint.sh: no such file or directory`.
```bash
docker build -t sql-thunderstorm -f SqlThunderstorm.Web/Dockerfile .
```

## Configuration Notes

- Target Framework: .NET 10.0
- Nullable reference types enabled across all projects
- Implicit usings enabled
- Web project configured for Docker deployment on Linux
- User secrets configured for Web project (ID: ceadd66f-8713-4e8d-91b3-6ca0d4e55cbc)
- `appsettings.json` contains example hostnames (`*.example.com`) and credentials — replace them (consider User Secrets) before deploying

## Testing

- Test framework: xUnit.net v3 (`xunit.v3`, test projects are executables: `OutputType` `Exe`) on **Microsoft.Testing.Platform**, enabled for `dotnet test` by `global.json` (`test.runner`): no `Microsoft.NET.Test.Sdk`, `xunit.runner.visualstudio` or `coverlet.collector`. `dotnet test` takes `--solution`/`--project` (not a positional path), xUnit options after them (`--filter-class`, `--report-xunit-trx`…). Pass `TestContext.Current.CancellationToken` to async calls (analyzer xUnit1051)
- Tests located in `SqlThunderstorm.Infrastructure.SQLServer.Test/SqlServerServiceTests.cs`
- 10 integration tests that require the 3 SQL Server containers from `docker compose up -d`, plus 1 unit test (unregistered engine)
- Server addresses read from `TEST_SQLSERVER_HOST_1/2/3` and `TEST_SQLSERVER_PORT_1/2/3` env vars (defaults `localhost:14330-14332`)
- `SqlThunderstorm.Infrastructure.ClickHouse.Test`: unit tests for `ClickHouseScriptSplitter` and `ClickHouseValueConverter`, plus `ClickHouseEngineTests` (integration, need `sql-thunderstorm-clickhouse-dev`; `TEST_CLICKHOUSE_HOST`/`TEST_CLICKHOUSE_PORT`, default `localhost:18123`)
- `SqlThunderstorm.Infrastructure.PostgreSql.Test`: unit tests for `PostgreSqlValueConverter`, plus `PostgreSqlEngineTests` (integration, need `sql-thunderstorm-postgresql-dev`; `TEST_POSTGRESQL_HOST`/`TEST_POSTGRESQL_PORT`, default `localhost:15432`)
- `SqlThunderstorm.Infrastructure.MySql.Test`: unit tests for `MySqlValueConverter`, plus `MySqlEngineTests` (integration, need `sql-thunderstorm-mysql-dev`; `TEST_MYSQL_HOST`/`TEST_MYSQL_PORT`, default `localhost:13306`)
- `SqlThunderstorm.Infrastructure.Oracle.Test`: unit tests for `OracleScriptSplitter`, `OracleValueConverter` and `OracleTarget`, plus `OracleEngineTests` (integration, need `sql-thunderstorm-oracle-dev`; `TEST_ORACLE_HOST`/`TEST_ORACLE_PORT`, default `localhost:11521`)
- Every engine test class also covers `ListDatabasesAsync` against its dev container (databases found, system ones excluded, wrong password reported as an error); `MySqlSystemSchemaTests` and `OracleTargetTests` cover the pure parts
- `SqlThunderstorm.Web.Test`: unit tests (no database) for `LocalizationTests` (language switch URL, plurals, French; `TestTranslations.English` = the real files, no language detection), `ThirdPartyLicensesTests` (the Licenses page lists exactly the `PackageReference`s of the shipped projects with their versions), `ExceptionHandlingMiddleware` (400/500/redirect/aborted request), `SqlScriptImporterDownloadTests` (download failures → `ScriptImportException`), `ServerDatabaseSelection` (Browse marking/adding), `SettingsFormMapper.ToServer` (typed / stored / cleared password), `JsonSqlThunderstormConfigurationStore` (`JsonSqlThunderstormConfigurationStoreTests`: the seed written and never with `Users`, encrypted password read back, account hash and passkeys stored verbatim, a nullable property left out read as null, an incomplete file refused), accounts through the real Identity registration (`AccountIdentityTests` with `IdentityTestHost` over `InMemoryConfigurationStore`: first Admin, duplicate name, password policy, last Admin, rename keeps hash/stamp, reset changes the stamp, login any case, wrong/unknown, lockout after 5 failures, rehash of an older hash), `UserEditForm` (`UserEditFormTests`: input bound only) and `UserSession` (`UserSessionTests`: deleted account, changed stamp, renamed, changed role, `IsAllowed` for hub calls), passkeys through Identity (`PasskeyStoreTests`: stored and found by credential id, update of the counter, removal renews the stamp, invalid ids, password reset keeps them, sign-in without a pending challenge fails; the WebAuthn signatures are Identity's) and `JsonExecutionHistoryStore` (`JsonExecutionHistoryStoreTests`: account kept, older file without `ExecutedBy`) and `SqlScriptImporter` archives (`SqlScriptImporterArchiveTests`: zip/7z fixtures of `Fixtures/` made with 7-Zip: content, root only, encrypted, truncated, detection by signature)

## Implementation Status

The application is fully implemented and operational:

1. **Client-Side SQL File Management** (`SqlThunderstorm.Web/wwwroot/js/sqlthunderstorm.js`)
   - Files stored in browser localStorage under `sqlthunderstorm.files`
   - Create, edit, save, delete, reorder — no server round-trip; import of `.sql`/`.zip`/`.7z` (local or URL) extracted by `/api/scriptimport`
   - Monaco Editor integration for SQL editing

2. **Dependency Injection** (`SqlThunderstorm.Web/Program.cs`)
   - `ISqlEngine` implementations registered as Singleton (one per DBMS), `ISqlService` as Scoped
   - Configuration bound from `appsettings.json`

3. **Configuration** (`SqlThunderstorm.Web/appsettings.json`)
   - Multiple environments, server connection details, and database lists per environment
   - **IMPORTANT**: Update server hostnames and credentials before deployment

4. **API Controllers** - RESTful API organized by use case

   **EnvironmentsController** (`/api/environments`):
   - `GET /api/environments` - Get available environments and databases

   **QueryExecutionController** (`/api/queryexecution`):
   - `POST /api/queryexecution/execute` - Execute SQL query across selected databases

5. **Client-Side Application**
   - Monaco Editor with SQL syntax highlighting
   - Environment and database selection
   - Query execution with results displayed in tabular format
   - **Bootstrap modals for all user interactions** (no JavaScript alerts)

### Development Notes

- SQL files are per-browser (localStorage): no `SqlFiles/` directory is created or expected
- The dev SQL Server stack is started with `docker compose up -d`

## Development Guidelines

### C# Coding Standards

**Explicit Types (no `var`)**

**IMPORTANT**: Never use `var` except for anonymous types (`new { ... }`). Always write the explicit type.

```csharp
// ✅ GOOD - Explicit type
List<ResultTable> tables = [];
string message = "hello";
int count = 42;

// ✅ GOOD - var only for anonymous types
var anonymous = new { Name = "test", Value = 42 };

// ❌ BAD - var for known types
var tables = [];
var message = "hello";
var count = 42;
```

**String Interpolation**

**IMPORTANT**: Always use string interpolation (`$"..."`) instead of `string.Format`, string concatenation (`+`), or other formatting methods.

```csharp
// ✅ GOOD - String interpolation
string message = $"{count} row affected";
string path = $"{server.HostName}:{server.Port}";

// ❌ BAD - string.Format
string message = string.Format("{0} row affected", count);

// ❌ BAD - string concatenation
string message = count + " row affected";
string path = server.HostName + ":" + server.Port;
```

**Required Init on Models**

**IMPORTANT**: All properties on domain entities, request DTOs, and response DTOs must use `required init`. No exceptions.

```csharp
// ✅ GOOD - required init on all properties
public class Server
{
    public required string HostName { get; init; }
    public required int Port { get; init; }
    public required string? DefaultUserName { get; init; }
}

// ❌ BAD - missing required
public class Server
{
    public required string HostName { get; init; }
    public int Port { get; init; }
    public string? DefaultUserName { get; init; }
}
```

**Note**: Options classes bound with `IOptions<T>` (`AuthOptions`, `HistoryOptions`) use `set` with default values and are exempt from this rule. The editable configuration models (`SqlThunderstormConfiguration` and its children) are **not** exempt: `required init`, no default value (see Editable Configuration).

**Immutable Collections (IReadOnlyList)**

**IMPORTANT**: All collection properties on domain entities, request DTOs, and response DTOs must use `IReadOnlyList<T>`. Never use `List<T>` or arrays (`T[]`) on model properties.

```csharp
// ✅ GOOD - IReadOnlyList on model properties
public class ResultTable
{
    public required IReadOnlyList<string> Columns { get; init; }
    public required IReadOnlyList<Dictionary<string, object?>> Rows { get; init; }
}

// ❌ BAD - List or array on model properties
public class ResultTable
{
    public required string[] Columns { get; init; }
    public required List<Dictionary<string, object?>> Rows { get; init; }
}
```

**Note**: `List<T>` is acceptable for local variables and implementation details inside services/controllers. Only model properties must use `IReadOnlyList<T>`.

**Primary Constructors (C# 12+)**

**IMPORTANT**: Primary constructors are **mandatory** for dependency injection (controllers, services, hubs, middleware, background services: any class whose constructor receives services), and the rule for any class with constructor parameters. No traditional constructor.

**IMPORTANT**: No duplicated fields: use the constructor parameter directly (`logger.LogInformation(...)`), never copy it into a field (`private readonly ILogger<X> _logger = logger;`). A field is only for a value **computed** from a parameter once (`configurationStore.Current`, `options.Value.Path`, `dataProtectionProvider.CreateProtector(...)`, `i18N.Settings()`).

```csharp
// ✅ GOOD - Primary constructor, parameters used directly
public class QueryExecutionController(
    ILogger<QueryExecutionController> logger,
    ISqlService sqlService,
    ISqlThunderstormConfigurationStore configurationStore) : ControllerBase
{
    private readonly SqlThunderstormConfiguration _configuration = configurationStore.Current; // computed: allowed

    [HttpPost("execute")]
    public async Task<IActionResult> ExecuteQuery([FromBody] ExecuteQueryRequest request)
    {
        logger.LogInformation("Executing on {Count} database(s)", request.Databases.Length);
        // ... sqlService.ExecuteAsync(...)
    }
}

// ❌ BAD - Parameter copied into a field
public class QueryExecutionController(ILogger<QueryExecutionController> logger) : ControllerBase
{
    private readonly ILogger<QueryExecutionController> _logger = logger;
}

// ❌ BAD - Traditional constructor
public class QueryExecutionController : ControllerBase
{
    private readonly ILogger<QueryExecutionController> _logger;

    public QueryExecutionController(ILogger<QueryExecutionController> logger)
    {
        _logger = logger;
    }
}
```

**Single Return Statement**

**IMPORTANT**: Methods must have a single return statement at the end. No early returns, no `return` in `if/else` branches.

```csharp
// ✅ GOOD - Single return
int Clamp(int value, int min, int max)
{
    int result;

    if (value < min)
    {
        result = min;
    }
    else if (value > max)
    {
        result = max;
    }
    else
    {
        result = value;
    }

    return result;
}

// ❌ BAD - Multiple returns
int Clamp(int value, int min, int max)
{
    if (value < min) return min;
    if (value > max) return max;
    return value;
}
```

### Controller Organization

Controllers are organized by use case following RESTful principles:
- **One controller per domain concept** (Environments, QueryExecution)
- **Consistent HTTP verbs**: GET (read), POST (create), PUT (update), DELETE (delete)
- **API controllers** use `[ApiController]` and `[Route("api/[controller]")]` attributes
- **MVC controllers** (HomeController) only serve views, no business logic
- **Always use primary constructors** for dependency injection, parameters used directly (no field copying them)
- **No `try`/`catch` in controllers**: exceptions go to `ExceptionHandlingMiddleware` (see Exception Handling below)

### Exception Handling

`Middleware/ExceptionHandlingMiddleware.cs` (registered by `app.UseMiddleware<ExceptionHandlingMiddleware>()` first in the pipeline) is the **only** place where request exceptions become responses:
- `ScriptImportException` → **400** ProblemDetails (`application/problem+json`, `title`, `detail` = its message, `traceId`), logged as a warning. The browser shows `detail` (`importErrorMessage` in `sqlthunderstorm.js`)
- `OperationCanceledException` of an aborted request (client gone) → nothing written, logged at debug level
- anything else → **500**, logged as an error: ProblemDetails for `/api`, `/hubs` and `[ApiController]` endpoints (generic `detail` with the trace id, **never** the exception message, which may hold connection strings), a redirection to `/Home/Error` for MVC pages
- an exception thrown once the response has started is rethrown (nothing can be answered)

Rules:
- ❌ **Never write `try`/`catch` in a controller**: let the exception reach the middleware
- ✅ An error the **user** must see is a dedicated exception thrown by the service (e.g. `SqlScriptImporter` turns network failures, refused addresses and download timeouts into `ScriptImportException`); map a new kind of user error in the middleware
- ✅ An expected outcome that is not an error stays a **result**, computed by a service that may catch (e.g. `DatabaseBrowser` turns the 30 s Browse timeout into a `DatabaseListResult` failure shown in the modal)
- The SignalR hub (`QueryExecutionHub`) is not a controller and is not covered by the HTTP middleware: it keeps catching per script to report the failure to the client and in the history

### Model Organization

**IMPORTANT**: Models are organized by controller/feature area in separate subdirectories with one class per file.

**IMPORTANT**: Enums and data objects of the web application (configuration, history, accounts, results of services) are models too: `Models/<Feature>/`, one type per file, never in `Services/`. Only what SQL execution needs belongs to the `SqlThunderstorm.Domain` project (see Architecture Scope).

**Structure:**
```
Models/
├── Account/             # Login form, accounts and sessions (AccountController, Identity)
├── Users/               # Account form and sidebar (UsersController)
├── Configuration/        # Editable configuration models, Options classes (appsettings.json binding)
├── History/             # Stored executions and History view models
├── QueryExecution/      # Request models for QueryExecutionController
│   └── ExecuteQueryRequest.cs
└── ErrorViewModel.cs    # MVC view models
```

**Rules:**
- ✅ **One class per file** - Each request DTO gets its own file
- ✅ **Organize by controller** - Create a subdirectory named after the controller (without "Controller" suffix)
- ✅ **Namespace matches folder** - `Models/QueryExecution/` → `namespace SqlThunderstorm.Web.Models.QueryExecution`
- ✅ **Use `required init` for DTOs** - Request DTOs use `required init` for immutability (see Property Declaration Standard below)
- ❌ **Never group models** - Don't put multiple classes in one file
- ❌ **Never inline in controllers** - Always create separate model files

**Property Declaration Standard:**

**Request DTOs - Use `required init`:**
```csharp
// ✅ GOOD - required init (immutable DTOs)
public class ExecuteQueryRequest
{
    public required string Environment { get; init; }
    public required string[] Databases { get; init; }
    public required string Query { get; init; }
}

// ❌ BAD - set accessor on request DTOs
public class ExecuteQueryRequest
{
    public required string Environment { get; set; }
    public required string[] Databases { get; set; }
    public required string Query { get; set; }
}
```

**Options Classes - Use `set`:**
```csharp
// ✅ GOOD - set accessor and default values for the Options pattern
public class HistoryOptions
{
    public int RetentionDays { get; set; } = 7;
}
```

**IMPORTANT Exception:** Only classes used with the ASP.NET Core **Options Pattern** (`IOptions<T>`, `Configure<T>`, `BindConfiguration`) use `set`, because their defaults apply to whatever the configuration leaves out. A model read with `IConfiguration.GetSection().Get<T>()` or `JsonSerializer` stays `required init` without default (the reflection binder sets `init` properties and ignores `required`): what the source leaves out stays `null`/`default` (no completion step: the application writes every property).

**Summary:**
- ✅ **Request DTOs** (API input) → `required init` (immutable)
- ✅ **Domain Entities** → `required init` (immutable)
- ✅ **View Models** (MVC) → `init` (immutable, MVC model binding supports it)
- ✅ **Editable configuration models** (`SqlThunderstormConfiguration`…, stored in `sqlthunderstorm.config.json`) → `required init`, no default value
- ⚠️ **Options Classes** (`IOptions<T>`) → `set` with defaults (mutable, required for the Options pattern)

Benefits of `required init` for DTOs:
- **Immutability** - Objects cannot be modified after creation
- **Required initialization** - Compiler enforces all properties are set
- **Thread-safe** - No risk of concurrent modifications
- **Intent clarity** - Signals this is a data transfer object

### Model Validation

**IMPORTANT**: All request DTOs must have validation attributes using `System.ComponentModel.DataAnnotations`.

**Validation Attributes to Use:**
```csharp
using System.ComponentModel.DataAnnotations;

public class ExecuteQueryRequest
{
    [Required(ErrorMessage = "Environment is required")]
    [StringLength(100, MinimumLength = 1, ErrorMessage = "Environment name must be between 1 and 100 characters")]
    public required string Environment { get; init; }

    [Required(ErrorMessage = "At least one database must be selected")]
    [MinLength(1, ErrorMessage = "At least one database must be selected")]
    public required string[] Databases { get; init; }

    [Required(ErrorMessage = "Query is required")]
    [StringLength(100000, MinimumLength = 1, ErrorMessage = "Query must be between 1 and 100000 characters")]
    public required string Query { get; init; }
}
```

**Common Validation Attributes:**
- `[Required]` - Property must have a value
- `[StringLength(max, MinimumLength = min)]` - String length constraints
- `[MinLength(n)]` - Minimum length for collections/arrays
- `[MaxLength(n)]` - Maximum length for collections/arrays
- `[RegularExpression(pattern)]` - Pattern matching for strings
- `[Range(min, max)]` - Numeric range validation
- `[EmailAddress]` - Email format validation
- `[Url]` - URL format validation

**Where validation is enforced (no custom filter):**

- **API controllers** (`[ApiController]`): ASP.NET Core answers **400** by itself before the action runs (`ValidationProblemDetails`, the messages in `errors`, read by `sqlthunderstorm.js`). The action never tests `ModelState`
- **MVC form actions** (Login, Settings, History purge): the action tests `ModelState.IsValid` and redisplays the form with its errors (or answers 400 for an AJAX form). Never let an invalid form reach the processing
- **Field errors in views**: `asp-for` on the input (adds `input-validation-error`) and `<span class="qs-field-error" asp-validation-for="…">`, never a hand-written ModelState lookup. A form whose fields belong to a property of the view model posts with that prefix (`[Bind(Prefix = nameof(UsersViewModel.Editor))]`, errors added as `Editor.Name`); lists in a `for` loop: `asp-for="Editor!.Environment.Servers[s].HostName"`. A hidden value the server recomputes (password token, Clear) uses `name="@Html.NameFor(…)"` with an explicit `value`, because `asp-for` would put the posted value back. Settings sets `ViewContext.ClientValidationEnabled = false` (no `data-val-*`): its structural buttons post half-filled rows

```csharp
// API: nothing to write, [ApiController] rejects an invalid request with a 400
[HttpPost("execute")]
public async Task<IActionResult> ExecuteQuery([FromBody] ExecuteQueryRequest request)
{
    // ...
    return Ok(response);
}

// MVC form: redisplay with errors
[HttpPost]
public async Task<IActionResult> Login(LoginForm form, string? returnUrl)
{
    IActionResult result;

    if (ModelState.IsValid)
    {
        // Process...
        result = RedirectToAction("Index", "Home");
    }
    else
    {
        result = View(form);
    }

    return result;
}
```

**Validation Rules:**
- ✅ **Always add validation attributes** to request DTO and form properties
- ✅ **API controllers carry `[ApiController]`**: it is what rejects invalid input, no `if (!ModelState.IsValid)` in them
- ✅ **MVC form actions test `ModelState.IsValid`** themselves
- ❌ **No global validation filter** and no attribute to opt out of one
- ❌ **Never trust client input** - always validate on the server side

**Security Note:** Validation protects against malicious input and helps prevent:
- SQL injection (via length limits)
- Denial of service (via size constraints)

## UI/UX Guidelines

**IMPORTANT**: Server-side rendering first. All display/rendering logic must be done in Razor views (`.cshtml`) as much as possible. Keep JavaScript processing to a strict minimum — JS should only handle what is inherently client-side (localStorage, Monaco editor) and the minimal wiring needed to call APIs and inject server-rendered HTML. Rules:

- ✅ **Render all static UI in `.cshtml`** - environments, servers, databases, result tables, etc. are rendered by Razor views/partials (e.g. `_Results.cshtml`), never built with JS DOM manipulation
- ✅ **Return HTML partials from controllers** - dynamic data (e.g. query results) is rendered server-side in a partial view and injected via a single `innerHTML` assignment
- ✅ **Use pure CSS for UI state** - show/hide driven by checkbox state uses CSS `:has()` (e.g. `.env-panel:has(.env-checkbox:not(:checked)) .env-databases { display: none; }`), not JS event handlers
- ✅ **Compute selection data server-side** - if a UI element cannot be deselected (e.g. databases), do not send it from the client; the server expands it (all databases of selected environments)
- ❌ **Never build HTML strings or DOM nodes in JS** (`innerHTML +=`, `document.createElement`, template literals with markup) for display purposes
- ❌ **Never duplicate display logic in JS** when a view/partial already renders it

**IMPORTANT**: No inline CSS in `.cshtml`: no `style="…"` attribute, no `<style>` block. Every style goes in `wwwroot/css/sqlthunderstorm-theme.css` as a class; a state toggled by JS is a class (e.g. `.is-stopping` on the Execute button shows the stop icon), never `element.style.display`.

**IMPORTANT**: JavaScript must NEVER select elements by CSS class. Always use `id` or `data-*` attributes for JS-to-DOM binding:

- ✅ **Use IDs**: `document.getElementById('myButton')`
- ✅ **Use data attributes**: `document.querySelector('[data-role="file-link"]')`, `document.querySelectorAll('[data-role="env-checkbox"]:checked')`
- ✅ **Use data attributes for tab switching**: `[data-tab]`, `[data-tab-content]`, `[data-result-mode]`
- ❌ **Never use class selectors in JS**: `document.querySelector('.qs-file-link')`, `document.querySelectorAll('.env-checkbox:checked')`

This keeps CSS (styling) and JS (behavior) concerns fully decoupled. Classes are for styling only.

**IMPORTANT**: This application uses Bootstrap modals for all user interactions. Never use JavaScript `alert()`, `confirm()`, or `prompt()` functions. Instead:

- **Errors**: Use `showError(message)` - displays a modal with red header
- **Success messages**: Use `showSuccess(message)` - displays a modal with green header
- **Information**: Use `showInfo(message)` - displays a modal with blue header
- **User input**: Create a dedicated modal in `Index.cshtml` with form fields

Modals available:
- `createFileModal`, `deleteConfirmModal`, `clearAllConfirmModal` (Clear all button at the bottom of the scripts panel), `importModal`, `executeModal` - in `Views/Home/Index.cshtml`
- `restoreConfirmModal` - in `Views/History/Index.cshtml`
- `deleteGroupModal`, `deleteEnvironmentModal`, `browseDatabasesModal` (Browse result, server-rendered, opened on load) - in `Views/Settings/Index.cshtml`
- `deleteUserModal` - in `Views/Users/Index.cshtml`
- `deletePasskeyModal-<n>` (one per passkey) - in `Views/Users/_Passkeys.cshtml`
- `errorModal`, `successModal`, `infoModal` - in `Views/Shared/_MessageModals.cshtml`, rendered by `_Layout` on every page

Their texts come from the page's `client` translations (see Translations): `showError(message('fileExists', { file }))`, never a literal.

Helper functions in `sqlthunderstorm.js`:
```javascript
showError(message)    // Red modal for errors
showSuccess(message)  // Green modal for success
showInfo(message)     // Blue modal for info
```
