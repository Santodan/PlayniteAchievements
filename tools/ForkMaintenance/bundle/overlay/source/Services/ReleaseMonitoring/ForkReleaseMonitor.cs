using ForkLog = PlayniteAchievements.Services.Logging.ForkLogger;
using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Threading.Tasks;
using Playnite.SDK;
using PlayniteAchievements.Models;

namespace PlayniteAchievements.Services.ReleaseMonitoring
{
    internal sealed class ForkReleaseMonitor
    {
        private const string ForkInstallerManifestUrl = "https://raw.githubusercontent.com/santodan/PlayniteAchievements/main/InstallerManifest.yaml";
        internal const string ForkReleasesUrl = "https://github.com/santodan/PlayniteAchievements/releases/latest";

        private readonly IPlayniteAPI _api;
        private readonly PlayniteAchievementsSettings _settings;
        private readonly NotificationPublisher _notifications;
        private readonly Action _persistSettings;
        private readonly ILogger _logger;

        public ForkReleaseMonitor(
            IPlayniteAPI api,
            PlayniteAchievementsSettings settings,
            NotificationPublisher notifications,
            Action persistSettings,
            ILogger logger)
        {
            _api = api;
            _settings = settings;
            _notifications = notifications;
            _persistSettings = persistSettings;
            _logger = logger;
        }

        /// <param name="manual">Asked for by the user: a version that was already announced is announced again.</param>
        /// <returns>The newer version, or null when there is none or the check failed.</returns>
        public async Task<string> CheckForForkReleaseAsync(bool manual = false)
        {
            try
            {
                if (_settings?.Persisted == null || (!manual && !_settings.Persisted.EnableNotifications))
                {
                    return null;
                }

                var currentVersion = GetInstalledVersion();
                if (string.IsNullOrWhiteSpace(currentVersion))
                {
                    return null;
                }

                var forkVersion = await DownloadLatestForkVersionAsync().ConfigureAwait(false);
                if (string.IsNullOrWhiteSpace(forkVersion) || !IsVersionNewer(forkVersion, currentVersion))
                {
                    return null;
                }

                if (!manual && string.Equals(
                    _settings.Persisted.LastForkReleaseNotificationVersion,
                    forkVersion,
                    StringComparison.OrdinalIgnoreCase))
                {
                    return null;
                }

                if (!string.Equals(
                    _settings.Persisted.LastForkReleaseNotificationVersion,
                    forkVersion,
                    StringComparison.OrdinalIgnoreCase))
                {
                    _settings.Persisted.LastForkReleaseNotificationVersion = forkVersion;
                    _persistSettings?.Invoke();
                }

                var dispatcher = _api?.MainView?.UIDispatcher;
                if (dispatcher != null)
                {
                    dispatcher.Invoke(() => _notifications?.ShowForkReleaseAvailable(forkVersion, ForkReleasesUrl, manual));
                }
                else
                {
                    _notifications?.ShowForkReleaseAvailable(forkVersion, ForkReleasesUrl, manual);
                }

                return forkVersion;
            }
            catch (Exception ex)
            {
                ForkLog.Wrap(_logger)?.Debug(ex, "Failed checking for Santodan fork releases.");
                return null;
            }
        }

        /// <summary>
        /// The settings button's check. It only reports: no notification, and nothing is saved, because
        /// saving while the settings window is open would also store edits the user may still cancel.
        /// </summary>
        /// <returns>The installed version, and the newer one or null when up to date. Throws when the check fails.</returns>
        public static async Task<(string Installed, string Newer)> GetUpdateStatusAsync()
        {
            var installed = GetInstalledVersion();
            if (string.IsNullOrWhiteSpace(installed))
            {
                throw new InvalidOperationException("The installed version could not be read from extension.yaml.");
            }

            var latest = await DownloadLatestForkVersionAsync().ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(latest))
            {
                throw new InvalidOperationException("The latest version could not be read from the release list.");
            }

            return (installed, IsVersionNewer(latest, installed) ? latest : null);
        }

        private static string GetInstalledVersion()
        {
            try
            {
                var assemblyDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
                var extensionYaml = Path.Combine(assemblyDir ?? string.Empty, "extension.yaml");
                if (!File.Exists(extensionYaml))
                {
                    return null;
                }

                return ParseVersionFromYaml(File.ReadAllText(extensionYaml), false);
            }
            catch
            {
                return null;
            }
        }

        private static async Task<string> DownloadLatestForkVersionAsync()
        {
            using (var httpClient = new HttpClient())
            {
                httpClient.Timeout = TimeSpan.FromSeconds(15);
                var yaml = await httpClient.GetStringAsync(ForkInstallerManifestUrl).ConfigureAwait(false);
                return ParseVersionFromYaml(yaml, true);
            }
        }

        private static string ParseVersionFromYaml(string yaml, bool allowListEntry)
        {
            if (string.IsNullOrWhiteSpace(yaml))
            {
                return null;
            }

            foreach (var rawLine in yaml.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var line = rawLine.Trim();
                if (line.StartsWith("Version:", StringComparison.OrdinalIgnoreCase))
                {
                    return line.Substring("Version:".Length).Trim();
                }

                if (allowListEntry && line.StartsWith("- Version:", StringComparison.OrdinalIgnoreCase))
                {
                    return line.Substring("- Version:".Length).Trim();
                }
            }

            return null;
        }

        private static bool IsVersionNewer(string candidateVersion, string currentVersion)
        {
            var candidate = ParseVersion(candidateVersion);
            var current = ParseVersion(currentVersion);
            if (candidate == null || current == null)
            {
                return !string.Equals(candidateVersion, currentVersion, StringComparison.OrdinalIgnoreCase);
            }

            return candidate > current;
        }

        private static Version ParseVersion(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return null;
            }

            var cleaned = value.Trim().TrimStart('v', 'V');
            var parts = cleaned.Split('.').Where(part => !string.IsNullOrWhiteSpace(part)).ToList();
            while (parts.Count < 3)
            {
                parts.Add("0");
            }

            Version parsed;
            return Version.TryParse(string.Join(".", parts.Take(4)), out parsed) ? parsed : null;
        }
    }
}