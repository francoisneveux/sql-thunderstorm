
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.SignalR;
using Serilog;
using Serilog.Sinks.SystemConsole.Themes;
using SqlThunderstorm.Domain.Services;
using SqlThunderstorm.Infrastructure.ClickHouse.Service;
using SqlThunderstorm.Infrastructure.MySql.Service;
using SqlThunderstorm.Infrastructure.Oracle.Service;
using SqlThunderstorm.Infrastructure.PostgreSql.Service;
using SqlThunderstorm.Infrastructure.SQLServer.Service;
using SqlThunderstorm.Web.Models.Account;
using SqlThunderstorm.Web.Hubs;
using SqlThunderstorm.Web.Localization;
using SqlThunderstorm.Web.Middleware;
using SqlThunderstorm.Web.Models.Configuration;
using SqlThunderstorm.Web.Services;
using System.Security.Cryptography.X509Certificates;

// {Message:j}: the values of a message are written as JSON (strings quoted, line breaks and control characters
// escaped), so a value from a request (user name, file name...) cannot forge a log line (CodeQL cs/log-forging).
// Never ":l", which writes strings raw.
const string consoleOutputTemplate = "{Timestamp:HH:mm:ss.fff} [{Level:u3}] {Message:j}{NewLine}{Exception}";

Log.Logger = new LoggerConfiguration()
    .WriteTo.Console(theme: SystemConsoleTheme.Colored, applyThemeToRedirectedOutput: true, outputTemplate: consoleOutputTemplate)
    .CreateBootstrapLogger();

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
builder.Host.UseSerilog((context, services, configuration) => configuration
    .ReadFrom.Configuration(context.Configuration)
    .ReadFrom.Services(services)
    .Enrich.FromLogContext()
    .WriteTo.Console(theme: SystemConsoleTheme.Colored, applyThemeToRedirectedOutput: true,
        outputTemplate: consoleOutputTemplate));

// English/French UI: typed translations (I18Next.Net), language from the URL prefix (/fr/...), see AppLanguages.
builder.Services.AddAppLocalization();
// Invalid input: [ApiController] answers 400 (ValidationProblemDetails) by itself, MVC form actions test ModelState
// to redisplay the form with its errors.
IMvcBuilder mvc = builder.Services.AddControllersWithViews()
    // ErrorMessage of the validation attributes = a translation key (Translations.Keys...), translated by I18Next's IStringLocalizer
    .AddDataAnnotationsLocalization();

if (builder.Environment.IsDevelopment())
{
    mvc.AddRazorRuntimeCompilation();
}

IDataProtectionBuilder dataProtection = builder.Services.AddDataProtection()
    .SetApplicationName("SqlThunderstorm");

string certPath = Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
    ".aspnet", "DataProtection-Keys", "dataprotection-cert.pfx");

if (File.Exists(certPath))
{
    X509Certificate2 cert = X509CertificateLoader.LoadPkcs12FromFile(certPath, "");
    dataProtection.ProtectKeysWithCertificate(cert);
}

// Cookie login with the accounts of Settings > Users (stored hashed in the configuration file). No account = the
// application is public; as soon as one exists, every endpoint (MVC, API, hub) requires a signed-in user unless marked
// [AllowAnonymous] (AccountController, Error page). Decided on each request (AccountRequirement): no restart needed.
builder.Services.Configure<AuthOptions>(builder.Configuration.GetSection(AuthOptions.SectionName));
AuthOptions authOptions = builder.Configuration.GetSection(AuthOptions.SectionName).Get<AuthOptions>() ?? new AuthOptions();
// Accounts: ASP.NET Core Identity's UserManager/SignInManager over the configuration file (JsonUserStore)
builder.Services.AddAccounts(builder.Configuration);
builder.Services.AddSingleton<AuthState>();
builder.Services.AddSingleton<IAuthorizationHandler, AccountRequirementHandler>();
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = "sqlthunderstorm.auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        options.LoginPath = "/Account/Login";
        options.LogoutPath = "/Account/Logout";
        options.AccessDeniedPath = "/Account/AccessDenied";
        options.ExpireTimeSpan = TimeSpan.FromHours(Math.Max(1, authOptions.SessionHours));
        options.SlidingExpiration = true;
        // API and SignalR clients get a status code, never a redirection to the login page
        options.Events.OnRedirectToLogin = context => RedirectOrStatus(context, StatusCodes.Status401Unauthorized);
        options.Events.OnRedirectToAccessDenied = context => RedirectOrStatus(context, StatusCodes.Status403Forbidden);
        // The account of the cookie is checked on every request: deleted or password changed = signed out,
        // renamed or role changed in Settings = cookie reissued
        options.Events.OnValidatePrincipal = ValidateSessionAsync;
    })
    // Challenge of a passkey ceremony (Identity's SignInManager), between the options and the signed credential
    .AddPasskeyStateCookie();

// Every endpoint: public while there is no account, else a signed-in user. Settings: an Admin (everyone while public).
builder.Services.AddAuthorizationBuilder()
    .AddPolicy(AuthPolicies.Settings, policy => policy.AddRequirements(new AccountRequirement { AdminOnly = true }))
    .SetFallbackPolicy(new AuthorizationPolicyBuilder().AddRequirements(new AccountRequirement { AdminOnly = false }).Build());

builder.Services.AddSingleton<ISqlThunderstormConfigurationStore, JsonSqlThunderstormConfigurationStore>();
builder.Services.AddSingleton<SettingsFormMapper>();
builder.Services.Configure<HistoryOptions>(builder.Configuration.GetSection(HistoryOptions.SectionName));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IExecutionHistoryStore, JsonExecutionHistoryStore>();
builder.Services.AddHostedService<HistoryPurgeService>();
// One ISqlEngine per supported DBMS (a new engine = a new Infrastructure.* project registered here).
builder.Services.AddSingleton<ISqlEngine, SqlServerEngine>();
builder.Services.AddSingleton<ISqlEngine, ClickHouseEngine>();
builder.Services.AddSingleton<ISqlEngine, PostgreSqlEngine>();
builder.Services.AddSingleton<ISqlEngine, MySqlEngine>();
builder.Services.AddSingleton<ISqlEngine, OracleEngine>();
builder.Services.AddScoped<ISqlService, SqlService>();
builder.Services.AddScoped<DatabaseResolver>();
builder.Services.AddScoped<DatabaseBrowser>();
// Script import (Home > Import): downloads a .sql/.zip/.7z from a URL server-side (no CORS), link-local addresses refused.
builder.Services.AddSingleton<SqlScriptImporter>();
builder.Services.AddHttpClient(SqlScriptImporter.HttpClientName, client => client.Timeout = TimeSpan.FromSeconds(60))
    .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
    {
        ConnectCallback = SqlScriptImporter.ConnectAsync,
        AllowAutoRedirect = true,
        MaxAutomaticRedirections = 5,
        AutomaticDecompression = System.Net.DecompressionMethods.All,
    });
builder.Services.AddSignalR(options =>
{
    options.MaximumParallelInvocationsPerClient = 10;
    // An open connection is not re-authorized by HTTP: every call checks the account again (AccountHubFilter)
    options.AddFilter<AccountHubFilter>();
});

WebApplication app = builder.Build();

// Load (or seed on first start) the persisted configuration now, so a broken file fails fast.
SqlThunderstormConfiguration startupConfiguration = app.Services.GetRequiredService<ISqlThunderstormConfigurationStore>().Current;
Log.Information("{GroupCount} group(s), {EnvironmentCount} environment(s) configured",
    startupConfiguration.Groups.Length,
    startupConfiguration.Groups.Sum(g => g.Environments.Length));
Log.Information("Authentication {AuthState}", startupConfiguration.Users.Length > 0
    ? $"enabled ({startupConfiguration.Users.Count(u => u.Role == AuthRole.Admin)} admin, {startupConfiguration.Users.Count(u => u.Role == AuthRole.User)} user account(s))"
    : "disabled: no account, the application is public (add one in Settings > Users)");
IReadOnlyList<string> legacyAuthSettings = LegacyAuthSettings.Find(app.Configuration);
if (legacyAuthSettings.Count > 0)
{
    Log.Warning("{Settings} no longer create accounts and are ignored: accounts are managed in Settings > Users. {State}",
        string.Join(", ", legacyAuthSettings),
        startupConfiguration.Users.Length == 0 ? "There is no account yet: the application is PUBLIC until an Admin is created there." : "Remove these settings.");
}
if (startupConfiguration.Users.Length > 0 && !startupConfiguration.Users.Any(u => u.Role == AuthRole.Admin))
{
    Log.Warning("No Admin account is configured: nobody can open Settings");
}

// Every request exception is turned into a response here (400 import errors, 500 otherwise): controllers never catch.
app.UseMiddleware<ExceptionHandlingMiddleware>();
app.UseStaticFiles();
app.UseRouting();
app.UseAppLocalization();
app.UseAuthentication();
app.UseAuthorization();

// Pages carry the language as first segment (/fr/History); without it (/, links from outside) the page is served in
// English and the _Layout head script redirects to the language saved in localStorage.
app.MapControllerRoute(
    name: "localized",
    pattern: $"{{{AppLanguages.RouteKey}:regex({AppLanguages.RouteConstraint})}}/{{controller=Home}}/{{action=Index}}/{{id?}}");
app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");
app.MapHub<QueryExecutionHub>("/hubs/query");

await app.RunAsync();

static async Task ValidateSessionAsync(CookieValidatePrincipalContext context)
{
    ISqlThunderstormConfigurationStore store = context.HttpContext.RequestServices.GetRequiredService<ISqlThunderstormConfigurationStore>();
    SessionCheck check = UserSession.Check(context.Principal!, store.Current.Users);

    if (check.Status == SessionStatus.Rejected)
    {
        context.RejectPrincipal();
        await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    }
    else if (check.Status == SessionStatus.Changed)
    {
        context.ReplacePrincipal(UserSession.CreatePrincipal(check.User!, CookieAuthenticationDefaults.AuthenticationScheme));
        context.ShouldRenew = true;
    }
}

static Task RedirectOrStatus(Microsoft.AspNetCore.Authentication.RedirectContext<CookieAuthenticationOptions> context, int statusCode)
{
    PathString path = context.Request.Path;
    if (path.StartsWithSegments("/api") || path.StartsWithSegments("/hubs"))
    {
        context.Response.StatusCode = statusCode;
    }
    else
    {
        context.Response.Redirect(context.RedirectUri);
    }

    return Task.CompletedTask;
}

