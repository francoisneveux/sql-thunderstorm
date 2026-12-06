using SqlThunderstorm.Web.Models.Home;
using SqlThunderstorm.Web.Services;
using System.Xml.Linq;

namespace SqlThunderstorm.Web.Test
{
    /// <summary>
    /// The Licenses page (<see cref="ThirdPartyLicenses.DirectPackages"/>) lists exactly the packages of the shipped
    /// projects, with the versions of their <c>.csproj</c>.
    /// </summary>
    public class ThirdPartyLicensesTests
    {
        [Fact]
        public void DirectPackages_MatchThePackageReferencesOfTheShippedProjects()
        {
            SortedSet<string> referenced = new(ShippedPackageReferences(), StringComparer.OrdinalIgnoreCase);
            SortedSet<string> listed = new(ThirdPartyLicenses.DirectPackages.Select(Describe), StringComparer.OrdinalIgnoreCase);

            Assert.Equal(referenced, listed);
        }

        private static string Describe(LicensedPackage package)
        {
            return $"{package.Name} {package.Version}";
        }

        private static IEnumerable<string> ShippedPackageReferences()
        {
            DirectoryInfo solution = SolutionDirectory();
            IEnumerable<FileInfo> projects = solution.GetDirectories("SqlThunderstorm.*")
                .Where(directory => !directory.Name.EndsWith(".Test", StringComparison.Ordinal))
                .SelectMany(directory => directory.GetFiles("*.csproj"));

            return projects
                .SelectMany(project => XDocument.Load(project.FullName).Descendants("PackageReference"))
                .Select(reference => (Name: (string?)reference.Attribute("Include") ?? string.Empty, Version: (string?)reference.Attribute("Version") ?? string.Empty))
                .Where(reference => !ThirdPartyLicenses.BuildTooling.Contains(reference.Name, StringComparer.OrdinalIgnoreCase))
                .Select(reference => $"{reference.Name} {reference.Version}")
                .Distinct(StringComparer.OrdinalIgnoreCase);
        }

        private static DirectoryInfo SolutionDirectory()
        {
            DirectoryInfo? directory = new(AppContext.BaseDirectory);

            while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "SqlThunderstorm.sln")))
            {
                directory = directory.Parent;
            }

            return directory ?? throw new InvalidOperationException($"SqlThunderstorm.sln not found above {AppContext.BaseDirectory}");
        }
    }
}
