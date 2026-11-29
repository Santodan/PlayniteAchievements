using System;
using System.Collections.Generic;
using System.Linq;
using Playnite.SDK;
using Playnite.SDK.Models;
using PlayniteAchievements.Models;

namespace PlayniteAchievements.Services
{
    public class NotificationPublisher
    {
        private readonly IPlayniteAPI _api;
        private readonly PlayniteAchievementsSettings _settings;
        private readonly ILogger _logger;

        public NotificationPublisher(IPlayniteAPI api, PlayniteAchievementsSettings settings, ILogger logger)
        {
            _api = api;
            _settings = settings;
            _logger = logger;
        }

        /// <summary>
        /// Reports an unattended background refresh that fell short — a provider threw, a provider
        /// needs re-authentication, or the run failed outright. A clean refresh says nothing, so
        /// seeing this always means something wants attention rather than being routine noise.
        /// There is no per-feature setting; only the plugin-wide notification switch silences it.
        /// </summary>
        public void ShowRefreshFailed(string status)
        {
            if (_settings?.Persisted?.EnableNotifications != true)
                return;

            var title = ResourceProvider.GetString("LOCPlayAch_Title_PluginName");
            var text = string.IsNullOrWhiteSpace(status)
                ? ResourceProvider.GetString("LOCPlayAch_Error_RebuildFailed")
                : status;

            try
            {
                _api.Notifications.Add(new NotificationMessage(
                    $"PlayniteAchievements-RefreshFailed-{Guid.NewGuid()}",
                    $"{title}\n{text}",
                    NotificationType.Error));
            }
            catch (Exception ex)
            {
                _logger?.Debug(ex, "Failed to show refresh failure notification.");
            }
        }

        public void ShowThemeAutoMigrated(string themeName)
        {
            if (_settings?.Persisted?.EnableNotifications != true)
            {
                return;
            }

            var title = ResourceProvider.GetString("LOCPlayAch_ThemeMigration_AutoMigratedTitle");
            if (string.IsNullOrWhiteSpace(title))
            {
                title = "Theme Auto-Migrated";
            }

            var displayName = string.IsNullOrWhiteSpace(themeName) ? "Theme" : themeName;

            var message = string.Format(
                ResourceProvider.GetString("LOCPlayAch_ThemeMigration_AutoMigratedMessage"),
                displayName);

            var restart = ResourceProvider.GetString("LOCPlayAch_ThemeMigration_RestartRequired");

            var text = $"{message}\n{restart}";

            try
            {
                _api.Notifications.Add(new NotificationMessage(
                    $"PlayniteAchievements-ThemeAutoMigrated-{Guid.NewGuid()}",
                    $"{title}\n{text}",
                    NotificationType.Info));
            }
            catch (Exception ex)
            {
                _logger?.Debug(ex, "Failed to show theme auto-migrated notification.");
            }
        }

        private static string AuthNotificationId(string providerKey) => $"PlayAch-AuthFailed-{providerKey}";

        public void ShowProviderAuthFailed(List<string> providerKeys)
        {
            if (providerKeys == null || providerKeys.Count == 0)
                return;

            var pluginName = ResourceProvider.GetString("LOCPlayAch_Title_PluginName");

            foreach (var providerKey in providerKeys)
            {
                try
                {
                    var providerName = GetLocalizedProviderName(providerKey);
                    var message = string.Format(
                        ResourceProvider.GetString("LOCPlayAch_Notification_ProviderAuthFailed"),
                        providerName);

                    var capturedKey = providerKey;
                    _api.Notifications.Add(new NotificationMessage(
                        AuthNotificationId(providerKey),
                        $"{pluginName}\n{message}",
                        NotificationType.Error,
                        () => OpenPluginSettingsForProvider(capturedKey)));
                }
                catch (Exception ex)
                {
                    _logger?.Debug(ex, $"Failed to show auth notification for {providerKey}.");
                }
            }
        }

        /// <summary>
        /// Clears the auth-failed notification for the given providers. Callers pass the providers
        /// their refresh actually spoke to, so a refresh cannot clear an unrelated provider's
        /// warning.
        /// </summary>
        public void ClearProviderAuthNotifications(IEnumerable<string> providerKeys)
        {
            if (providerKeys == null)
                return;

            foreach (var providerKey in providerKeys)
            {
                try
                {
                    _api.Notifications.Remove(AuthNotificationId(providerKey));
                }
                catch (Exception ex)
                {
                    _logger?.Debug(ex, $"Failed to clear auth notification for {providerKey}.");
                }
            }
        }

        private const string RefreshNoticeId = "PlayAch-RefreshNotice";

        /// <summary>
        /// Reports a requested refresh that could not run: no authenticated platform, or no
        /// enabled and authenticated platform for the requested games. One entry is kept; a
        /// repeat replaces it. Clicking it opens the plugin settings.
        /// </summary>
        public void ShowRefreshNotice(string message)
        {
            if (string.IsNullOrWhiteSpace(message))
                return;

            try
            {
                var pluginName = ResourceProvider.GetString("LOCPlayAch_Title_PluginName");
                _api.Notifications.Remove(RefreshNoticeId);
                _api.Notifications.Add(new NotificationMessage(
                    RefreshNoticeId,
                    $"{pluginName}\n{message}",
                    NotificationType.Error,
                    OpenPluginSettings));
            }
            catch (Exception ex)
            {
                _logger?.Debug(ex, "Failed to show refresh notice notification.");
            }
        }

        public void ClearRefreshNotice()
        {
            try
            {
                _api.Notifications.Remove(RefreshNoticeId);
            }
            catch (Exception ex)
            {
                _logger?.Debug(ex, "Failed to clear refresh notice notification.");
            }
        }

        private void OpenPluginSettings()
        {
            try
            {
                var plugin = PlayniteAchievementsPlugin.Instance;
                if (plugin == null)
                    return;

                _api.MainView.OpenPluginSettings(plugin.Id);
            }
            catch (Exception ex)
            {
                _logger?.Debug(ex, "Failed to open plugin settings from notification click.");
            }
        }

        private static string GetLocalizedProviderName(string providerKey)
        {
            var resourceKey = $"LOCPlayAch_Provider_{providerKey}";
            var name = ResourceProvider.GetString(resourceKey);
            return !string.IsNullOrWhiteSpace(name) ? name : providerKey;
        }

        private void OpenPluginSettingsForProvider(string providerKey)
        {
            try
            {
                var plugin = PlayniteAchievementsPlugin.Instance;
                if (plugin == null)
                    return;

                Views.SettingsControl.PendingNavigationProviderKey = providerKey;
                _api.MainView.OpenPluginSettings(plugin.Id);
            }
            catch (Exception ex)
            {
                _logger?.Debug(ex, "Failed to open plugin settings from notification click.");
            }
        }
    }
}
