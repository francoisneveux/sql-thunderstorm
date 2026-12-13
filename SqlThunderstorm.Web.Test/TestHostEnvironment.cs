using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace SqlThunderstorm.Web.Test
{
    /// <summary>Host environment whose content root is a test directory (file-based stores).</summary>
    internal sealed class TestHostEnvironment(string contentRootPath) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Development;
        public string ApplicationName { get; set; } = "SqlThunderstorm.Web.Test";
        public string ContentRootPath { get; set; } = contentRootPath;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
