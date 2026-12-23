using System;
using System.Threading;
using System.Threading.Tasks;
using Playnite.SDK;
using PlayniteAchievements.Providers.Exophase;

namespace PlayniteAchievements.Services.Refresh
{
    // Santodan: Exophase pages read only for icons and rarity have no provider to open its human
    // check, so it is offered here once the whole refresh has run (#93).
    public partial class RefreshRuntime
    {
        private const string ExophaseVerificationNotificationId = "PlayniteAchievements-ExophaseVerification";

        /// <summary>
        /// A single game the user refreshed gets the check at once and is read again; any other
        /// refresh gets one notification to open it.
        /// </summary>
        private async Task OfferExophaseVerificationAsync(
            bool openNow,
            Func<Task> refreshAgain,
            CancellationToken cancel)
        {
            var url = ExophaseApiClient.TakeBlockedPage();
            if (url == null || _api == null)
            {
                return;
            }

            try
            {
                var client = new ExophaseApiClient(_api, _logger, null);
                if (openNow)
                {
                    if (await client.VerifyBlockedPageAsync(url, cancel).ConfigureAwait(false))
                    {
                        await refreshAgain().ConfigureAwait(false);
                        // Still blocked: ask again on the next refresh, not in a loop.
                        ExophaseApiClient.TakeBlockedPage();
                    }

                    return;
                }

                var dispatcher = _api.MainView.UIDispatcher;
                dispatcher.BeginInvoke(new Action(() =>
                {
                    _api.Notifications.Remove(ExophaseVerificationNotificationId);
                    _api.Notifications.Add(new NotificationMessage(
                        ExophaseVerificationNotificationId,
                        ResourceProvider.GetString("LOCPlayAch_Exophase_VerificationNotification"),
                        NotificationType.Info,
                        () => _ = client.VerifyBlockedPageAsync(url, CancellationToken.None)));
                }));
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                _logger?.Error(ex, "[Exophase] Could not offer browser verification.");
            }
        }
    }
}
