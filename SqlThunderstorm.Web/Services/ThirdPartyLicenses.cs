using SqlThunderstorm.Web.Models.Home;

namespace SqlThunderstorm.Web.Services
{
    /// <summary>
    /// Third-party components shown on the Licenses page (<c>/Home/Licenses</c>).
    /// <see cref="DirectPackages"/> must list every <c>PackageReference</c> of the shipped projects (Web, Domain,
    /// Infrastructure.*) with its exact version, except <see cref="BuildTooling"/>: <c>ThirdPartyLicensesTests</c>
    /// fails when a package is added, removed or upgraded without updating this list.
    /// </summary>
    public static class ThirdPartyLicenses
    {
        /// <summary>Packages used only at build time (not shipped), left out of the page.</summary>
        public static readonly IReadOnlyList<string> BuildTooling =
        [
            "Microsoft.VisualStudio.Azure.Containers.Tools.Targets",
            "I18Next.Net.Generators"
        ];

        public static readonly IReadOnlyList<LicensedPackage> DirectPackages =
        [
            new LicensedPackage { Name = "Humanizer", Version = "3.0.10", License = "MIT" },
            new LicensedPackage { Name = "I18Next.Net", Version = "2.0.0", License = "Apache-2.0" },
            new LicensedPackage { Name = "I18Next.Net.Extensions", Version = "2.0.0", License = "Apache-2.0" },
            new LicensedPackage { Name = "Microsoft.AspNetCore.Mvc.Razor.RuntimeCompilation", Version = "10.0.16", License = "MIT" },
            new LicensedPackage { Name = "Microsoft.Bcl.Cryptography", Version = "10.0.16", License = "MIT" },
            new LicensedPackage { Name = "Serilog.AspNetCore", Version = "11.0.1", License = "Apache-2.0" },
            new LicensedPackage { Name = "Serilog.Settings.Configuration", Version = "11.0.1", License = "Apache-2.0" },
            new LicensedPackage { Name = "SharpCompress", Version = "0.50.12", License = "MIT" },
            new LicensedPackage { Name = "System.Text.Json", Version = "11.0.1", License = "MIT" },
            new LicensedPackage { Name = "Dapper", Version = "2.1.100", License = "Apache-2.0" },
            new LicensedPackage { Name = "Microsoft.Data.SqlClient", Version = "8.0.0", License = "MIT" },
            new LicensedPackage { Name = "ClickHouse.Driver", Version = "1.7.0", License = "Apache-2.0" },
            new LicensedPackage { Name = "Npgsql", Version = "11.0.0", License = "PostgreSQL" },
            new LicensedPackage { Name = "MySqlConnector", Version = "3.0.0", License = "MIT" },
            new LicensedPackage { Name = "Oracle.ManagedDataAccess.Core", Version = "23.26.401", License = "Oracle Free Use Terms and Conditions" }
        ];

        public static readonly IReadOnlyList<LicensedPackage> ClientLibraries =
        [
            new LicensedPackage { Name = "Bootstrap", Version = "5.1.0", License = "MIT" },
            new LicensedPackage { Name = "Bootstrap Icons", Version = "1.11.3", License = "MIT" },
            new LicensedPackage { Name = "Monaco Editor", Version = "0.43.0", License = "MIT" },
            new LicensedPackage { Name = "SheetJS CE — xlsx", Version = "—", License = "Apache-2.0" },
            new LicensedPackage { Name = "@microsoft/signalr (ASP.NET Core SignalR JS client)", Version = "—", License = "MIT" },
            new LicensedPackage { Name = "aspnet-client-validation", Version = "—", License = "MIT" },
            new LicensedPackage { Name = "JetBrains Mono", Version = "—", License = "SIL OFL 1.1" },
            new LicensedPackage { Name = "Space Grotesk", Version = "—", License = "SIL OFL 1.1" }
        ];
    }
}
