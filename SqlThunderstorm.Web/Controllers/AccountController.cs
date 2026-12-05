using System.Security.Claims;
using I18Next.Net;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using SqlThunderstorm.Web.Filters;
using SqlThunderstorm.Web.Localization;
using SqlThunderstorm.Web.Models.Account;
using SqlThunderstorm.Web.Models.Configuration;
using SqlThunderstorm.Web.Services;

namespace SqlThunderstorm.Web.Controllers
{
    /// <summary>
    /// Cookie login/logout of the optional authentication (<c>SqlThunderstorm:Auth</c>). When the
    /// authentication is disabled, both pages just go back to Home.
    /// </summary>
    [AllowAnonymous]
    public class AccountController(
        ILogger<AccountController> logger,
        IOptions<AuthOptions> authOptions,
        LoginValidator loginValidator,
        II18Next i18n) : Controller
    {
        private readonly ILogger<AccountController> _logger = logger;
        private readonly AuthOptions _authOptions = authOptions.Value;
        private readonly LoginValidator _loginValidator = loginValidator;
        private readonly II18Next _i18n = i18n;

        [HttpGet]
        public IActionResult Login(string? returnUrl)
        {
            IActionResult result = !_authOptions.Enabled || User.Identity?.IsAuthenticated == true
                ? RedirectToLocal(returnUrl)
                : View(new LoginForm { Username = "", Password = "", ReturnUrl = returnUrl });

            return result;
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [ManualModelStateValidation]
        public async Task<IActionResult> Login(LoginForm form)
        {
            IActionResult result;
            AuthUserOptions? account = ModelState.IsValid && _authOptions.Enabled
                ? _loginValidator.Validate(form.Username, form.Password)
                : null;

            if (!_authOptions.Enabled)
            {
                result = RedirectToLocal(form.ReturnUrl);
            }
            else if (account is null)
            {
                if (ModelState.IsValid)
                {
                    _logger.LogWarning("Failed login for {Username} from {RemoteIp}", form.Username, HttpContext.Connection.RemoteIpAddress);
                    ModelState.AddModelError(string.Empty, await _i18n.Account().InvalidCredentialsAsync());
                }

                // Never send the typed password back to the browser
                result = View(form with { Password = "" });
            }
            else
            {
                ClaimsIdentity identity = new(
                    [new Claim(ClaimTypes.Name, account.Username!), new Claim(ClaimTypes.Role, account.Role.ToString())],
                    CookieAuthenticationDefaults.AuthenticationScheme);
                await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity));
                _logger.LogInformation("{Username} logged in ({Role})", account.Username, account.Role);
                result = RedirectToLocal(form.ReturnUrl);
            }

            return result;
        }

        /// <summary>Signed in, but the account's group may not open the page (e.g. a User on Settings).</summary>
        [HttpGet]
        public IActionResult AccessDenied()
        {
            Response.StatusCode = StatusCodes.Status403Forbidden;

            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Logout()
        {
            if (_authOptions.Enabled)
            {
                await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            }

            return RedirectToAction(nameof(Login));
        }

        private IActionResult RedirectToLocal(string? returnUrl)
        {
            IActionResult result = !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl)
                ? LocalRedirect(returnUrl)
                : RedirectToAction(nameof(HomeController.Index), "Home");

            return result;
        }
    }
}
