using I18Next.Net;
using SqlThunderstorm.Domain.Entities;
using SqlThunderstorm.Domain.Services;
using SqlThunderstorm.Web.Localization;
using SqlThunderstorm.Web.Models.Settings;

namespace SqlThunderstorm.Web.Services
{
    /// <summary>
    /// "Browse" of the Settings page: lists the databases of a server with the credentials of the form, within
    /// <see cref="Timeout"/>. Every failure (no host, connection error, timeout) is a <see cref="DatabaseListResult"/>
    /// error shown in the modal; only the cancellation of the request itself propagates.
    /// </summary>
    public sealed class DatabaseBrowser(ISqlService sqlService, SettingsFormMapper mapper, II18Next i18n)
    {
        /// <summary>Longest wait for a server to list its databases (the engines also time out their connection).</summary>
        public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

        public async Task<DatabaseListResult> ListDatabasesAsync(ServerForm server, CancellationToken cancellationToken)
        {
            DatabaseListResult result;

            if (string.IsNullOrWhiteSpace(server.HostName))
            {
                result = DatabaseListResult.Failure(await i18n.Settings().HostFirstAsync());
            }
            else
            {
                using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(Timeout);

                try
                {
                    result = await sqlService.ListDatabasesAsync(
                        mapper.ToServer(server), ServerDatabaseSelection.DefaultServiceName(server), timeout.Token);
                }
                // Any exception: a driver may report the cancellation as its own error (e.g. a SqlException)
                catch (Exception) when (timeout.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
                {
                    result = DatabaseListResult.Failure(await i18n.Settings().BrowseTimeoutAsync(seconds: Timeout.TotalSeconds));
                }
            }

            return result;
        }
    }
}
