using System.Reflection;

namespace SqlThunderstorm.Web.Services
{
    /// <summary>
    /// Version of the running application, shown in the header: the informational version (<c>1.2.0</c>, or
    /// <c>1.2.0-feature-login.42</c> for an image built from another branch than main), from VersionPrefix/VersionSuffix
    /// (Directory.Build.props), or Version set by the CI through the Docker build argument VERSION.
    /// </summary>
    public static class AppVersion
    {
        public static string? Current { get; } = Read();

        private static string? Read()
        {
            Assembly assembly = typeof(AppVersion).Assembly;
            string? version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                ?? assembly.GetName().Version?.ToString(3);

            // Build metadata ("+sha") is not part of the version shown
            return version?.Split('+')[0];
        }
    }
}
