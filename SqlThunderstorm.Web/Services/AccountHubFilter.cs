using I18Next.Net;
using Microsoft.AspNetCore.SignalR;
using SqlThunderstorm.Web.Localization;

namespace SqlThunderstorm.Web.Services
{
    /// <summary>
    /// The cookie and the fallback policy are only checked when a SignalR connection opens: a connection opened while
    /// the application was public, or before its account was deleted or its password changed, would keep running
    /// queries. Every hub call checks the account again (<see cref="UserSession.IsAllowed"/>) and closes the connection
    /// when it is no longer allowed (the client then reconnects through the login).
    /// </summary>
    public sealed class AccountHubFilter(ISqlThunderstormConfigurationStore configurationStore, II18Next i18N) : IHubFilter
    {
        public async ValueTask<object?> InvokeMethodAsync(HubInvocationContext invocationContext, Func<HubInvocationContext, ValueTask<object?>> next)
        {
            HubCallerContext context = invocationContext.Context;
            if (!UserSession.IsAllowed(context.User ?? new System.Security.Claims.ClaimsPrincipal(), configurationStore.Current.Users))
            {
                context.Abort();
                throw new HubException(await i18N.Common().SessionEndedAsync());
            }

            return await next(invocationContext);
        }
    }
}
