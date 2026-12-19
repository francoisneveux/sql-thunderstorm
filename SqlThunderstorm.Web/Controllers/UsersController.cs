using I18Next.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using SqlThunderstorm.Web.Models.Account;
using SqlThunderstorm.Web.Models.Configuration;
using SqlThunderstorm.Web.Localization;
using SqlThunderstorm.Web.Models.Passkeys;
using SqlThunderstorm.Web.Models.Users;
using SqlThunderstorm.Web.Services;
using System.Security.Claims;

namespace SqlThunderstorm.Web.Controllers
{
    /// <summary>
    /// Settings &gt; Users: the login accounts, managed by ASP.NET Core Identity's <see cref="UserManager{TUser}"/> over the
    /// configuration file (<see cref="JsonUserStore"/>): password policy, unique names, hashing, security stamps and
    /// lockout are Identity's. Master-detail like Settings. No account = the application is public; saving the first one
    /// (an Admin) turns the login on at once. Saving an account also unlocks it.
    /// </summary>
    [Authorize(Policy = AuthPolicies.Settings)]
    [AutoValidateAntiforgeryToken]
    public class UsersController(
        ISqlThunderstormConfigurationStore configurationStore,
        UserManager<AppUser> userManager,
        IOptions<IdentityOptions> identityOptions,
        TimeProvider timeProvider,
        PasskeyService passkeyService,
        ILogger<UsersController> logger,
        II18Next i18N) : Controller
    {
        public const string MessageTempDataKey = "UsersMessage";
        public const string ErrorTempDataKey = "UsersError";

        private readonly Translations.UsersNamespace _text = i18N.Users();
        private readonly PasswordOptions _passwordOptions = identityOptions.Value.Password;

        [HttpGet]
        public IActionResult Index(string? user)
        {
            IReadOnlyList<UserConfiguration> users = configurationStore.Current.Users;
            UserConfiguration? selected = user is null ? users.FirstOrDefault() : UserAccounts.Find(users, user);
            UserEditForm? editor = selected is not null
                ? new UserEditForm { OriginalName = selected.Username, Name = selected.Username, Role = selected.Role, Password = null, PasswordConfirmation = null }
                : users.Count == 0 ? NewForm() : null;

            return View(BuildViewModel(editor));
        }

        [HttpGet]
        public IActionResult New()
        {
            return View(nameof(Index), BuildViewModel(NewForm()));
        }

        [HttpPost]
        // The form fields are named after the view model (Editor.Name...), so its tag helpers bind and show errors
        public async Task<IActionResult> Save([Bind(Prefix = nameof(UsersViewModel.Editor))] UserEditForm form)
        {
            IActionResult result;
            bool wasPublic = configurationStore.Current.Users.Length == 0;
            string name = form.Name.Trim();

            if (ModelState.IsValid)
            {
                IdentityResult saved = form.OriginalName is null
                    ? await CreateAsync(name, form.Role, form.Password)
                    : await EditAsync(form.OriginalName, name, form.Role, form.Password);
                await AddErrorsAsync(saved, form.OriginalName ?? name);
            }

            if (ModelState.IsValid)
            {
                await RefreshOwnSessionAsync(name);
                TempData[MessageTempDataKey] = wasPublic ? await _text.FirstSavedAsync(name: name) : await _text.SavedAsync(name: name);
                result = RedirectToAction(nameof(Index), new { user = name });
            }
            else
            {
                // Never send the typed password back to the browser
                result = View(nameof(Index), BuildViewModel(form with { Password = null, PasswordConfirmation = null }));
            }

            return result;
        }

        [HttpPost]
        public async Task<IActionResult> Delete(string originalName)
        {
            AppUser? user = await userManager.FindByNameAsync(originalName);
            IdentityResult deleted = user is null ? AccountNotFound() : await userManager.DeleteAsync(user);
            IActionResult result;

            if (deleted.Succeeded)
            {
                TempData[MessageTempDataKey] = await _text.DeletedAsync(name: originalName);
                result = RedirectToAction(nameof(Index));
            }
            else
            {
                TempData[ErrorTempDataKey] = (await ErrorMessageAsync(deleted.Errors.First(), originalName)).Message;
                result = RedirectToAction(nameof(Index), new { user = originalName });
            }

            return result;
        }

        /// <summary>
        /// Options of <c>navigator.credentials.create()</c> for a passkey of <paramref name="user"/>, asked by the page
        /// script before it posts the credential to <see cref="AddPasskey"/>.
        /// </summary>
        [HttpPost]
        public async Task<IActionResult> PasskeyOptions(string user)
        {
            UserConfiguration? stored = UserAccounts.Find(configurationStore.Current.Users, user);
            IActionResult result = stored is null
                ? NotFound()
                : Content(await passkeyService.MakeCreationOptionsAsync(stored), "application/json");

            return result;
        }

        /// <summary>Saves on the account <paramref name="user"/> the passkey just created by the admin's browser.</summary>
        [HttpPost]
        public async Task<IActionResult> AddPasskey(string user, PasskeyAddForm form)
        {
            UserConfiguration? stored = UserAccounts.Find(configurationStore.Current.Users, user);
            PasskeyRegistrationStatus? status = stored is not null && ModelState.IsValid
                ? await passkeyService.RegisterAsync(stored.Id, form.CredentialJson, form.Name)
                : null;

            if (status == PasskeyRegistrationStatus.Added)
            {
                logger.LogInformation("{Admin} added a passkey to {Username}", User.Identity?.Name, stored!.Username);
                TempData[MessageTempDataKey] = await _text.PasskeyAddedAsync(name: stored.Username);
            }
            else
            {
                TempData[ErrorTempDataKey] = ModelState.IsValid
                    ? await _text.PasskeyAddFailedAsync(name: user)
                    : ModelState.Values.SelectMany(v => v.Errors).First().ErrorMessage;
            }

            return RedirectToAction(nameof(Index), new { user });
        }

        /// <summary>
        /// Removes a passkey of <paramref name="user"/> (a lost device): its sessions end (new security stamp); an admin
        /// removing their own keeps this session.
        /// </summary>
        [HttpPost]
        public async Task<IActionResult> DeletePasskey(string user, string id)
        {
            UserConfiguration? stored = UserAccounts.Find(configurationStore.Current.Users, user);
            bool removed = stored is not null && await passkeyService.RemoveAsync(stored.Id, id);

            if (removed)
            {
                await RefreshOwnSessionAsync(stored!.Username);
                TempData[MessageTempDataKey] = await _text.PasskeyDeletedAsync(name: stored.Username);
            }
            else
            {
                TempData[ErrorTempDataKey] = await _text.PasskeyDeleteFailedAsync(name: user);
            }

            return RedirectToAction(nameof(Index), new { user });
        }

        // ---------------------------------------------------------------- Identity

        /// <summary>
        /// An admin who saved their own account keeps their session: a new password renews the security stamp, which
        /// would otherwise sign them out on the next request.
        /// </summary>
        private async Task RefreshOwnSessionAsync(string name)
        {
            UserConfiguration? saved = UserAccounts.Find(configurationStore.Current.Users, name);
            if (saved is not null && saved.Id == User.FindFirst(ClaimTypes.NameIdentifier)?.Value)
            {
                await UserSession.SignInAsync(HttpContext, saved);
            }
        }

        private async Task<IdentityResult> CreateAsync(string name, AuthRole role, string? password)
        {
            IdentityResult result = string.IsNullOrEmpty(password)
                ? IdentityResult.Failed(new IdentityError { Code = nameof(UserEditForm.Password), Description = "" })
                : await userManager.CreateAsync(new AppUser { UserName = name, Role = role }, password);

            return result;
        }

        /// <summary>
        /// Everything Identity and the Admin rule can refuse is checked before the first save (name, password, always
        /// an Admin), so a refused change saves nothing. Then: name and role (one save), the new password if any
        /// (Identity's reset: hash and new security stamp), and the lockout is lifted.
        /// </summary>
        private async Task<IdentityResult> EditAsync(string originalName, string name, AuthRole role, string? password)
        {
            AppUser? user = await userManager.FindByNameAsync(originalName);
            bool hasPassword = !string.IsNullOrEmpty(password);
            IdentityResult result = AccountNotFound();

            if (user is not null)
            {
                string originalId = user.Id;
                user.UserName = name;
                user.Role = role;
                List<IdentityError> errors = [];
                foreach (IUserValidator<AppUser> validator in userManager.UserValidators)
                {
                    errors.AddRange((await validator.ValidateAsync(userManager, user)).Errors);
                }
                if (hasPassword)
                {
                    errors.AddRange((await ValidatePasswordAsync(user, password!)).Errors);
                }
                IReadOnlyList<UserConfiguration> users = configurationStore.Current.Users;
                UserAccountError? adminError = UserAccounts.CheckAdmins(users, users.Select(u => u.Id == originalId ? WithRole(u, role) : u).ToList());
                if (adminError is not null)
                {
                    errors.Add(new IdentityError { Code = adminError.Value.ToString(), Description = adminError.Value.ToString() });
                }
                result = errors.Count == 0 ? await userManager.UpdateAsync(user) : IdentityResult.Failed([.. errors]);
            }

            if (result.Succeeded && hasPassword)
            {
                result = await userManager.ResetPasswordAsync(user!, await userManager.GeneratePasswordResetTokenAsync(user!), password!);
            }

            if (result.Succeeded && await userManager.IsLockedOutAsync(user!))
            {
                result = await userManager.ResetAccessFailedCountAsync(user!);
                result = result.Succeeded ? await userManager.SetLockoutEndDateAsync(user!, null) : result;
            }

            return result;
        }

        private static UserConfiguration WithRole(UserConfiguration user, AuthRole role)
        {
            return new UserConfiguration
            {
                Id = user.Id,
                Username = user.Username,
                PasswordHash = user.PasswordHash,
                SecurityStamp = user.SecurityStamp,
                ConcurrencyStamp = user.ConcurrencyStamp,
                Role = role,
                AccessFailedCount = user.AccessFailedCount,
                LockoutEnd = user.LockoutEnd,
                Passkeys = user.Passkeys
            };
        }

        private async Task<IdentityResult> ValidatePasswordAsync(AppUser user, string password)
        {
            List<IdentityError> errors = [];

            foreach (IPasswordValidator<AppUser> validator in userManager.PasswordValidators)
            {
                errors.AddRange((await validator.ValidateAsync(userManager, user, password)).Errors);
            }

            return errors.Count == 0 ? IdentityResult.Success : IdentityResult.Failed([.. errors]);
        }

        private static IdentityResult AccountNotFound()
        {
            return IdentityResult.Failed(new IdentityError { Code = nameof(UserAccountError.NotFound), Description = "" });
        }

        // ---------------------------------------------------------------- errors

        private async Task AddErrorsAsync(IdentityResult result, string name)
        {
            foreach (IdentityError error in result.Errors)
            {
                (string field, string message) = await ErrorMessageAsync(error, name);
                ModelState.AddModelError(field.Length == 0 ? field : $"{nameof(UsersViewModel.Editor)}.{field}", message);
            }
        }

        /// <summary>The form field and the translated message of an Identity error (its English description otherwise).</summary>
        private async Task<(string Field, string Message)> ErrorMessageAsync(IdentityError error, string name)
        {
            Translations.UsersNamespace.ErrorsGroup errors = _text.Errors;
            (string Field, string Message) result = error.Code switch
            {
                "DuplicateUserName" => (nameof(UserEditForm.Name), await errors.NameTakenAsync(name: name)),
                "InvalidUserName" => (nameof(UserEditForm.Name), await errors.InvalidNameAsync()),
                nameof(UserEditForm.Password) => (nameof(UserEditForm.Password), await errors.PasswordRequiredAsync()),
                "PasswordTooShort" => (nameof(UserEditForm.Password), await errors.PasswordTooShortAsync(length: _passwordOptions.RequiredLength.ToString())),
                "PasswordRequiresUniqueChars" => (nameof(UserEditForm.Password), await errors.PasswordUniqueCharsAsync(chars: _passwordOptions.RequiredUniqueChars.ToString())),
                "PasswordRequiresDigit" => (nameof(UserEditForm.Password), await errors.PasswordDigitAsync()),
                "PasswordRequiresLower" => (nameof(UserEditForm.Password), await errors.PasswordLowerAsync()),
                "PasswordRequiresUpper" => (nameof(UserEditForm.Password), await errors.PasswordUpperAsync()),
                "PasswordRequiresNonAlphanumeric" => (nameof(UserEditForm.Password), await errors.PasswordSymbolAsync()),
                nameof(UserAccountError.FirstMustBeAdmin) => (nameof(UserEditForm.Role), await errors.FirstMustBeAdminAsync()),
                nameof(UserAccountError.LastAdmin) => (nameof(UserEditForm.Role), await errors.LastAdminAsync(name: name)),
                nameof(UserAccountError.NotFound) => (string.Empty, await errors.NotFoundAsync(name: name)),
                "ConcurrencyFailure" => (string.Empty, await errors.ConcurrencyAsync()),
                _ => (string.Empty, await errors.OtherAsync(error: error.Description))
            };

            return result;
        }

        // ---------------------------------------------------------------- view

        private UsersViewModel BuildViewModel(UserEditForm? editor)
        {
            string? currentId = User.Identity?.IsAuthenticated == true ? User.FindFirst(ClaimTypes.NameIdentifier)?.Value : null;
            DateTimeOffset now = timeProvider.GetUtcNow();
            IReadOnlyList<UserConfiguration> users = configurationStore.Current.Users;
            UserConfiguration? edited = editor?.OriginalName is null ? null : UserAccounts.Find(users, editor.OriginalName);

            return new UsersViewModel
            {
                Users = users.Select(u => new UserSummary
                {
                    Name = u.Username,
                    Role = u.Role,
                    IsCurrent = u.Id == currentId,
                    IsLockedOut = u.LockoutEnd > now
                }).ToList(),
                Editor = editor,
                EditorLockedOut = edited?.LockoutEnd > now,
                EditorPasskeys = edited is null ? [] : PasskeyService.Summaries(edited.Passkeys, ClientTimeZone.From(Request)),
                PasswordMinLength = _passwordOptions.RequiredLength,
                PasswordComplexity = _passwordOptions.RequireDigit || _passwordOptions.RequireLowercase
                    || _passwordOptions.RequireUppercase || _passwordOptions.RequireNonAlphanumeric,
                ConfigFilePath = configurationStore.FilePath
            };
        }

        private UserEditForm NewForm()
        {
            // The first account must be an Admin: preselect it
            AuthRole role = configurationStore.Current.Users.Length == 0 ? AuthRole.Admin : AuthRole.User;

            return new UserEditForm { OriginalName = null, Name = "", Role = role, Password = null, PasswordConfirmation = null };
        }
    }
}
