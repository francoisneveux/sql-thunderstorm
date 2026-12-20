using I18Next.Net;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SqlThunderstorm.Web.Localization;
using SqlThunderstorm.Web.Models.Account;
using SqlThunderstorm.Web.Services;

namespace SqlThunderstorm.Web.Controllers
{
    /// <summary>
    /// Cookie login/logout with the accounts of Settings &gt; Users. While there is no account (public application),
    /// both pages just go back to Home.
    /// </summary>
    [AllowAnonymous]
    public class AccountController(
        ILogger<AccountController> logger,
        ISqlThunderstormConfigurationStore configurationStore,
        LoginValidator loginValidator,
        II18Next i18N) : Controller
    {
        [HttpGet]
        public IActionResult Login(string? returnUrl)
        {
            IActionResult result = !configurationStore.IsAuthEnabled() || User.Identity?.IsAuthenticated == true
                ? RedirectToLocal(returnUrl)
                : View(new LoginForm { Username = "", Password = "", ReturnUrl = returnUrl });

            return result;
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(LoginForm form)
        {
            IActionResult result;
            LoginResult? login = ModelState.IsValid && configurationStore.IsAuthEnabled()
                ? await loginValidator.ValidateAsync(form.Username, form.Password)
                : null;

            if (!configurationStore.IsAuthEnabled())
            {
                result = RedirectToLocal(form.ReturnUrl);
            }
            else if (login?.User is null)
            {
                if (login is not null)
                {
                    logger.LogWarning("Failed login for {Username} from {RemoteIp} ({Status})", form.Username, HttpContext.Connection.RemoteIpAddress, login.Status);
                    ModelState.AddModelError(string.Empty, login.Status == LoginStatus.LockedOut
                        ? await i18N.Account().LockedOutAsync()
                        : await i18N.Account().InvalidCredentialsAsync());
                }

                // Never send the typed password back to the browser
                result = View(form with { Password = "" });
            }
            else
            {
                await UserSession.SignInAsync(HttpContext, login.User);
                logger.LogInformation("{Username} logged in ({Role})", login.User.Username, login.User.Role);
                result = RedirectToLocal(form.ReturnUrl);
            }

            return result;
        }

        /// <summary>
        /// Options of <c>navigator.credentials.get()</c> for "Sign in with a passkey" (fetched by the page script); the
        /// challenge goes in the passkey state cookie.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> PasskeyOptions()
        {
            IActionResult result = configurationStore.IsAuthEnabled()
                ? Content(await loginValidator.MakePasskeyRequestOptionsAsync(), "application/json")
                : NotFound();

            return result;
        }

        /// <summary>The credential signed by the authenticator, posted by the page script once the user chose a passkey.</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> PasskeyLogin(PasskeyLoginForm form)
        {
            IActionResult result;
            LoginResult? login = ModelState.IsValid && configurationStore.IsAuthEnabled()
                ? await loginValidator.ValidatePasskeyAsync(form.CredentialJson)
                : null;

            if (!configurationStore.IsAuthEnabled())
            {
                result = RedirectToLocal(form.ReturnUrl);
            }
            else if (login?.User is null)
            {
                logger.LogWarning("Failed passkey login from {RemoteIp} ({Status})", HttpContext.Connection.RemoteIpAddress, login?.Status ?? LoginStatus.Failed);
                ModelState.Clear();
                ModelState.AddModelError(string.Empty, login?.Status == LoginStatus.LockedOut
                    ? await i18N.Account().LockedOutAsync()
                    : await i18N.Account().PasskeyFailedAsync());
                result = View(nameof(Login), new LoginForm { Username = "", Password = "", ReturnUrl = form.ReturnUrl });
            }
            else
            {
                await UserSession.SignInAsync(HttpContext, login.User);
                logger.LogInformation("{Username} logged in with a passkey ({Role})", login.User.Username, login.User.Role);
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
            if (User.Identity?.IsAuthenticated == true)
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
