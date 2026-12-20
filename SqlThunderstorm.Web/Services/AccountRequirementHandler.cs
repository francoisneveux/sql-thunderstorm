using Microsoft.AspNetCore.Authorization;
using SqlThunderstorm.Web.Models.Account;
using SqlThunderstorm.Web.Models.Configuration;
using SqlThunderstorm.Web.Services;

namespace SqlThunderstorm.Web.Services
{
    public sealed class AccountRequirementHandler(ISqlThunderstormConfigurationStore configurationStore) : AuthorizationHandler<AccountRequirement>
    {
        protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, AccountRequirement requirement)
        {
            bool allowed = !configurationStore.IsAuthEnabled()
                || (context.User.Identity?.IsAuthenticated == true
                    && (!requirement.AdminOnly || context.User.IsInRole(nameof(AuthRole.Admin))));
            if (allowed)
            {
                context.Succeed(requirement);
            }

            return Task.CompletedTask;
        }
    }
}
