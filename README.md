<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="SqlThunderstorm.Web/wwwroot/img/logo.svg">
    <img src="SqlThunderstorm.Web/wwwroot/img/logo-light.svg" alt="SQL Thunderstorm" height="64">
  </picture>
</p>

Run your SQL scripts on many databases at once and compare the results side by side.

<p align="center">
  <a href="demo/sql-thunderstorm-demo.mp4">
    <img src="demo/sql-thunderstorm-demo.gif" alt="SQL Thunderstorm demo: one script run on several databases in parallel" width="960">
  </a>
  <br>
  <a href="demo/sql-thunderstorm-demo.mp4">Watch the full demo (3 min, with sound)</a>
</p>

SQL Thunderstorm is an ASP.NET Core (.NET 10) web application: you write SQL in a Monaco editor, pick a
group of databases and one or more of its environments, and each script runs **in parallel** on every
database of those environments. Results stream back live (SignalR) and are kept in an execution
history.

## Features

- **Five engines**, chosen per server: SQL Server, ClickHouse, PostgreSQL, MySQL / MariaDB, Oracle
- **Groups → environments → servers → databases**, edited in the browser (Settings page); passwords are
  stored encrypted (ASP.NET Core Data Protection) and never sent back to the browser
- **Browse a server** from Settings: list its databases (Oracle: the schemas of a service) and add
  several at once with checkboxes, or still type a database name by hand
- **Parallel execution** with live results, stop button, several result sets per database
- **Results** grouped by database or detailed, exports to CSV, JSON, XLSX or the clipboard
- **History** of every execution (configurable retention, purge), reopenable in the editor
- **SQL files kept in the browser** (localStorage, autosaved): no file storage on the server
- **Optional login** (cookie authentication) with two groups, `Admin` and `User` (no Settings), switched on or off from docker compose
- Light / dark theme

## Quick start

### Published image

The CI publishes the image to GitHub Container Registry: `latest` (and `1.2.5`, `1.2`) from `main`, on every
merge (git tag `v1.2.5`); from any other branch, the branch name (`feature-login`, and `1.2.5-feature-login.<run>`).
The part of the version incremented by a merge comes from the name of the merged branch: `major/*` → major,
`feature/*` → minor, any other branch (`fix/…`, `chore/…`) → patch.

```bash
docker run -d -p 8080:8080 -v sql-thunderstorm-data:/app/data \
  -v sql-thunderstorm-keys:/home/app/.aspnet/DataProtection-Keys ghcr.io/francoisneveux/sql-thunderstorm:latest
```

Use the branch name as the tag (`:feature-login`) to try a prerelease. Both volumes are needed: without the keys, the passwords stored in the
configuration become unreadable when the container is recreated.

### Docker compose (development stack)

```bash
docker compose up -d
```

Builds the web app from the source (`sql-thunderstorm-web`, local image `sqlthunderstormweb`; add `--build` after a
change) and starts it with test databases holding sample data: 3 SQL Server
instances, ClickHouse, PostgreSQL, MySQL and Oracle. The web container listens on port 8080 inside Docker;
find the host port with `docker compose port sqlthunderstorm.web 8080`.

`docker-compose.override.yml` (loaded automatically) holds the build and the dev databases. To run only the
published application (`ghcr.io/francoisneveux/sql-thunderstorm:latest`, no build, no test database):

```bash
docker compose -f docker-compose.yml up -d
```

The dev databases read their passwords from these variables (shell or `.env` file). Each one has the same
built-in default, meant for a local machine only: set them if the ports are reachable from other hosts.

| Variable | Database (container, host port) | User |
|----------|---------------------------------|------|
| `SA_PASSWORD` | SQL Server × 3 (`sql-thunderstorm-sqlserver-dev-1/2/3`, 14330-14332) | `sa` |
| `CLICKHOUSE_PASSWORD` | ClickHouse (`sql-thunderstorm-clickhouse-dev`, 18123) | `sqlthunderstorm` |
| `POSTGRES_PASSWORD` | PostgreSQL (`sql-thunderstorm-postgresql-dev`, 15432) | `sqlthunderstorm` |
| `MYSQL_PASSWORD` | MySQL (`sql-thunderstorm-mysql-dev`, 13306), also the `root` password | `sqlthunderstorm` |
| `ORACLE_PASSWORD` | Oracle (`sql-thunderstorm-oracle-dev`, 11521, service `FREEPDB1`), also SYS/SYSTEM | `sqlthunderstorm` |

The passwords are only applied when a database volume is created: after changing one, run
`docker compose down -v` (deletes the data) and `docker compose up -d`. The SQL Thunderstorm configuration seeded
from `appsettings.Development.json` holds the default password: after changing one, update the servers in Settings.
The login accounts of the application itself are created in Settings > Users (see [Authentication](#authentication)).

### From source

```bash
dotnet run --project SqlThunderstorm.Web/SqlThunderstorm.Web.csproj --launch-profile http
```

Then open http://localhost:5108.

## Configuration

| Setting | Where | Default |
|---|---|---|
| Groups, environments, servers, databases | Settings page, saved to `data/sqlthunderstorm.config.json` (seeded on first start from the `SqlThunderstorm` section of `appsettings*.json`) | `appsettings.Development.json` seeds the dev stack |
| Configuration file path | `SqlThunderstorm:ConfigPath` | `data/sqlthunderstorm.config.json` |
| History folder / retention | `SqlThunderstorm:History:Path` / `SqlThunderstorm:History:RetentionDays` | `data/history` / 7 days |
| Login accounts | Settings > Users, saved hashed to the configuration file (see below) | none: the application is public |
| Login session length | `SqlThunderstorm:Auth:SessionHours` | 12 hours (sliding) |

Every `appsettings.json` value can be overridden by an environment variable, `:` becoming `__`
(e.g. `SqlThunderstorm__History__RetentionDays=30`).

### Adding databases from a server

In Settings, each server has a **Browse** button next to **+ Database**. It connects with the
server's host, port, default user and default password **as currently in the form** (a password
typed but not saved yet is used; ticking "clear" means no password) and lists its user databases,
system ones excluded, in a dialog with one database per line and a filter field. Databases the
server already lists are shown checked and disabled; tick the others and click **Add selected**,
then **Save**. Nothing is stored before Save, and a connection
error is shown in the page.

For **Oracle**, a database is `SERVICE` or `SERVICE/SCHEMA`, and a connection always needs a
service: a **service** field appears next to Browse (prefilled with the service of the server's
first database, e.g. `FREEPDB1`); Browse lists the schemas of that service that are not maintained
by Oracle and offers them as `SERVICE/SCHEMA`.

In Docker, `/app/data` (configuration + history) and `/home/app/.aspnet/DataProtection-Keys` (keys
that encrypt the passwords and the login cookie) are named volumes, so they survive a redeploy.
`docker compose down -v` deletes them.

## Authentication

SQL Thunderstorm has a light login: accounts created in **Settings > Users**, a server-rendered login
page and a session cookie. Nothing is configured by environment variable.

Each account has one role:

| Role | Can do |
|---|---|
| `Admin` | Everything: queries, History, **Settings** (groups, environments, servers, passwords, users) |
| `User` | Queries, History and the API, **no access to Settings** (the link is hidden, the page answers 403) |

**As long as there is no account, the application is public** (no login, everything accessible).
The first account must be an `Admin`: saving it turns the login on at once (no restart), and the next
page asks to sign in. Then:

- Every page redirects to `/Account/Login` until you sign in; you get back to the page you asked for.
- The API (`/api/environments`, `/api/queryexecution`) and the SignalR hub answer **401** without a
  valid session cookie (no redirection).
- **Sign out** is in the header, next to the user name and its role.
- The last `Admin` can be neither deleted nor turned into a `User`.
- Open sessions follow the changes made in Settings > Users: a deleted account or a changed password
  signs the session out, a rename or a changed role applies on the next page.

Accounts are handled by ASP.NET Core Identity (no database: its store is the configuration file):

- **Password policy** (NIST SP 800-63B): at least 12 characters with at least 4 different ones (a
  passphrase is fine), no mandatory digit/symbol, no expiry. It applies when a password is typed;
  existing ones keep working. Override it in `SqlThunderstorm:Auth:PasswordPolicy` (Identity's
  `PasswordOptions`: `RequiredLength`, `RequiredUniqueChars`, `RequireDigit`, `RequireUppercase`...).
- **Lockout**: 5 failed sign-ins in a row lock the account for 15 minutes; an Admin unlocks it by
  saving it in Settings > Users. Override it in `SqlThunderstorm:Auth:Lockout` (`MaxFailedAccessAttempts`,
  `DefaultLockoutTimeSpan`).
- Passwords are hashed with Identity's `PasswordHasher` (salted PBKDF2) and stored in the `Users` list
  of `data/sqlthunderstorm.config.json`; the password itself is never stored. A session lasts
  `SqlThunderstorm:Auth:SessionHours` hours without activity (default 12).

### Passkeys

Each user can also sign in with a **passkey** (fingerprint, face, PIN or security key, WebAuthn),
handled by ASP.NET Core Identity as well (no extra package):

- A user adds their passkeys themselves, from their own device: click your name at the top right
  (page **Passkeys**, open to both roles), name it, then **Add a passkey**. The browser or the password
  manager stores the private key; the configuration file only keeps the public key (`Passkeys` of the account).
- The login page offers **Sign in with a passkey** next to the password. A locked-out account stays locked.
- Removing a passkey (on the Passkeys page, or by an Admin in Settings > Users for a lost device) ends every
  session of the account. The password always stays: a passkey is an extra way in, not a replacement.
- Browsers only allow passkeys on **HTTPS** (or `http://localhost`). A passkey is bound to the host name
  it was created on: behind a reverse proxy that changes the `Host` header, set the public host name in
  `SqlThunderstorm:Auth:Passkey:ServerDomain` (Identity's `IdentityPasskeyOptions`, which also holds
  `UserVerificationRequirement`, `required` by default).

**Upgrading from the `SQLTHUNDERSTORM_AUTH_*` variables**: they (and `SqlThunderstorm:Auth:Enabled`,
`Username`, `Password`, `Role`, `Users`) are now ignored, and a warning at startup lists those still set.
Until an Admin is created in Settings > Users, the application is **public**: create it right after the
upgrade, then remove the variables.

**Admin locked out** after failed sign-ins: wait 15 minutes, or stop the application, set `LockoutEnd`
to `null` and `AccessFailedCount` to `0` for that account in `sqlthunderstorm.config.json`, and start it.
Keep at least two Admin accounts.

**Forgotten Admin password**: stop the application, remove the `Users` list from
`sqlthunderstorm.config.json` (the application becomes public again), start it and create a new Admin.

Enable accounts only behind a trusted network or a reverse proxy with HTTPS: anyone signed in can run
SQL on every configured database.

## Development

```bash
dotnet build SqlThunderstorm.sln
dotnet test --solution SqlThunderstorm.sln   # integration tests need the docker compose databases
```

| Project | Role |
|---|---|
| `SqlThunderstorm.Domain` | Entities, `ISqlService` / `ISqlEngine`, parallel execution |
| `SqlThunderstorm.Infrastructure.SQLServer` / `.ClickHouse` / `.PostgreSql` / `.MySql` / `.Oracle` | One `ISqlEngine` per DBMS, with its test project |
| `SqlThunderstorm.Web` | ASP.NET Core MVC application, API, SignalR hub (composition root) |
| `SqlThunderstorm.Web.Test` | Unit tests of the web logic (no database) |

Architecture notes and coding rules are in [AGENTS.md](AGENTS.md). The scripted demo video lives
in [demo/](demo/README.md).

## License

[Apache License 2.0](LICENSE)
