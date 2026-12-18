using I18Next.Net;
using Microsoft.AspNetCore.Mvc;
using SqlThunderstorm.Web.Localization;
using SqlThunderstorm.Web.Models.Configuration;
using SqlThunderstorm.Web.Models.Passkeys;
using SqlThunderstorm.Web.Services;
using System.Security.Claims;

namespace SqlThunderstorm.Web.Controllers
{
    /// <summary>
    /// The passkeys of the signed-in account (any role): only the user can register one, on their own device. The page
    /// script asks <see cref="CreationOptions"/>, calls <c>navigator.credentials.create()</c> and posts the credential
    /// to <see cref="Add"/>. Removing a passkey ends every session of the account (this one is signed in again). While
    /// the application is public (no account) the page goes back to Home.
    /// </summary>
    [AutoValidateAntiforgeryToken]
    public class PasskeysController(
        ISqlThunderstormConfigurationStore configurationStore,
        AuthState authState,
        PasskeyService passkeyService,
        ILogger<PasskeysController> logger,
        II18Next i18N) : Controller
    {
        public const string MessageTempDataKey = "PasskeysMessage";
        public const string ErrorTempDataKey = "PasskeysError";

        private readonly Translations.PasskeysNamespace _text = i18N.Passkeys();

        [HttpGet]
        public IActionResult Index()
        {
            UserConfiguration? user = CurrentUser();
            IActionResult result = user is null
                ? RedirectToAction(nameof(HomeController.Index), "Home")
                : View(new PasskeysViewModel
                {
                    UserName = user.Username,
                    Passkeys = PasskeyService.Summaries(user.Passkeys, ClientTimeZone.From(Request))
                });

            return result;
        }

        [HttpPost]
        public async Task<IActionResult> CreationOptions()
        {
            UserConfiguration? user = CurrentUser();
            IActionResult result = user is null
                ? NotFound()
                : Content(await passkeyService.MakeCreationOptionsAsync(user), "application/json");

            return result;
        }

        [HttpPost]
        public async Task<IActionResult> Add(PasskeyAddForm form)
        {
            UserConfiguration? user = CurrentUser();
            PasskeyRegistrationStatus? status = user is not null && ModelState.IsValid
                ? await passkeyService.RegisterAsync(user.Id, form.CredentialJson, form.Name)
                : null;

            if (status == PasskeyRegistrationStatus.Added)
            {
                logger.LogInformation("{Username} added a passkey", user!.Username);
                TempData[MessageTempDataKey] = await _text.AddedAsync();
            }
            else if (user is not null)
            {
                TempData[ErrorTempDataKey] = ModelState.IsValid
                    ? await _text.AddFailedAsync()
                    : ModelState.Values.SelectMany(v => v.Errors).First().ErrorMessage;
            }

            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        public async Task<IActionResult> Delete(string id)
        {
            UserConfiguration? user = CurrentUser();
            bool removed = user is not null && await passkeyService.RemoveAsync(user.Id, id);

            if (removed)
            {
                // The security stamp changed: keep this session, the others end
                UserConfiguration? saved = UserAccounts.FindById(configurationStore.Current.Users, user!.Id);
                if (saved is not null)
                {
                    await UserSession.SignInAsync(HttpContext, saved);
                }
                logger.LogInformation("{Username} removed a passkey", user.Username);
                TempData[MessageTempDataKey] = await _text.DeletedAsync();
            }
            else if (user is not null)
            {
                TempData[ErrorTempDataKey] = await _text.DeleteFailedAsync();
            }

            return RedirectToAction(nameof(Index));
        }

        /// <summary>The signed-in account; null while the application is public.</summary>
        private UserConfiguration? CurrentUser()
        {
            return authState.IsEnabled
                ? UserAccounts.FindById(configurationStore.Current.Users, User.FindFirst(ClaimTypes.NameIdentifier)?.Value)
                : null;
        }
    }
}
