using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SqlThunderstorm.Web.Models;
using SqlThunderstorm.Web.Models.Configuration;
using SqlThunderstorm.Web.Models.Home;
using SqlThunderstorm.Web.Services;
using System.Diagnostics;

namespace SqlThunderstorm.Web.Controllers;

public class HomeController(ISqlThunderstormConfigurationStore configurationStore) : Controller
{
    private readonly SqlThunderstormConfiguration _configuration = configurationStore.Current;

    [HttpGet]
    public IActionResult Index()
    {
        return View(_configuration);
    }

    [HttpGet]
    public IActionResult Licenses()
    {
        LicensesViewModel model = new()
        {
            Libraries = [.. ThirdPartyLicenses.DirectPackages, .. ThirdPartyLicenses.ClientLibraries]
        };

        return View(model);
    }

    [AllowAnonymous]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}
