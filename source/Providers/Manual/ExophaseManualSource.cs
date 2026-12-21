using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Playnite.SDK;
using PlayniteAchievements.Models.Achievements;
using PlayniteAchievements.Providers.Exophase;
using PlayniteAchievements.Providers;

namespace PlayniteAchievements.Providers.Manual
{
    /// <summary>
    /// Manual source implementation for Exophase. Reads public pages only: manual links take the
    /// achievement list and text, not the user's unlocks, so no Exophase sign-in is involved.
    /// Uses WebView for all requests to bypass Cloudflare protection.
    /// </summary>
    internal sealed class ExophaseManualSource : IManualSource, IManualSourceGameLookup
    {
        private readonly ExophaseApiClient _apiClient;
        private readonly ILogger _logger;

        public string SourceKey => "Exophase";
        public string SourceName => ResourceProvider.GetString("LOCPlayAch_Provider_Exophase");
        public bool IsAuthenticated => true;
        public ISessionManager AuthSession => null;

        public ExophaseManualSource(IPlayniteAPI playniteApi, ILogger logger)
        {
            // No cookie store: public pages only.
            _apiClient = new ExophaseApiClient(
                playniteApi ?? throw new ArgumentNullException(nameof(playniteApi)),
                logger,
                null);
            _logger = logger;
        }

        public async Task<List<ManualGameSearchResult>> SearchGamesAsync(string query, string language, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(query))
            {
                return new List<ManualGameSearchResult>();
            }

            try
            {
                var games = await _apiClient.SearchGamesAsync(query, ct).ConfigureAwait(false);
                if (games == null || games.Count == 0)
                {
                    return new List<ManualGameSearchResult>();
                }

                var results = new List<ManualGameSearchResult>(games.Count);
                foreach (var game in games)
                {
                    if (game == null || string.IsNullOrWhiteSpace(game.EndpointAwards))
                    {
                        _logger?.Debug("[ExophaseManualSource] Skipping game: null or no EndpointAwards");
                        continue;
                    }

                    // Extract the slug from the achievement URL for a stable identifier
                    var slug = ExophaseApiClient.ExtractSlugFromUrl(game.EndpointAwards);
                    if (string.IsNullOrWhiteSpace(slug))
                    {
                        _logger?.Debug($"[ExophaseManualSource] Skipping game '{game.Title}': could not extract slug from {game.EndpointAwards}");
                        continue;
                    }

                    // Get the icon URL - prefer O (original), then L (large), then M (medium)
                    var iconUrl = game.Images?.O ?? game.Images?.L ?? game.Images?.M;

                    // Build platform display string
                    var platformNames = game.Platforms != null && game.Platforms.Count > 0
                        ? string.Join(", ", game.Platforms.ConvertAll(p => p?.Name).FindAll(n => !string.IsNullOrWhiteSpace(n)))
                        : "";

                    _logger?.Debug($"[ExophaseManualSource] Adding result: {game.Title} | Platforms: {platformNames} | Slug: {slug}");

                    results.Add(new ManualGameSearchResult
                    {
                        SourceGameId = slug,
                        Name = game.Title ?? "Unknown Game",
                        IconUrl = iconUrl ?? string.Empty,
                        HasAchievements = true, // All Exophase games have achievements
                        Platforms = platformNames,
                        Region = game.GetRegionNames()
                    });
                }

                _logger?.Debug($"[ExophaseManualSource] Returning {results.Count} search results");
                return results;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger?.Error(ex, "Exophase search failed");
                return new List<ManualGameSearchResult>();
            }
        }

        public string TryParseGameId(string text) => ExophaseApiClient.TryParseGameSlug(text);

        /// <summary>The game's award page.</summary>
        public string GamePageUrl(string sourceGameId) => ExophaseApiClient.BuildUrlFromSlug(sourceGameId);

        /// <summary>Not looked up: reading a game page costs a browser load, so the slug stands for the game.</summary>
        public Task<ManualGameSearchResult> DescribeGameAsync(string sourceGameId, string language, CancellationToken ct) =>
            Task.FromResult<ManualGameSearchResult>(null);

        public Task<List<AchievementDetail>> GetAchievementsAsync(string sourceGameId, string language, CancellationToken ct)
            => GetAchievementsAsync(sourceGameId, language, ct, reportBlockedPage: false, allowVerification: false);

        internal Task<List<AchievementDetail>> GetAchievementsForRefreshAsync(
            string sourceGameId, string language, CancellationToken ct, bool allowVerification)
            => GetAchievementsAsync(sourceGameId, language, ct, reportBlockedPage: true, allowVerification: allowVerification);

        private async Task<List<AchievementDetail>> GetAchievementsAsync(
            string sourceGameId, string language, CancellationToken ct, bool reportBlockedPage, bool allowVerification)
        {
            if (string.IsNullOrWhiteSpace(sourceGameId))
            {
                return null;
            }

            // sourceGameId is the game slug (e.g., "shogun-showdown-steam")
            // Build the full URL from the slug
            try
            {
                var achievementUrl = ExophaseApiClient.BuildUrlFromSlug(sourceGameId);
                if (string.IsNullOrWhiteSpace(achievementUrl))
                {
                    _logger?.Debug($"Failed to build URL from slug: {sourceGameId}");
                    return null;
                }

                // The page in the plugin's language, else English: each game lists its own
                // languages, and some platforms' pages may offer none.
                var languageCode = ExophaseGamePageParser.TrophyLanguageCode(language);
                var achievements = await _apiClient.FetchAchievementsAsync(
                    ExophaseGamePageParser.LocalizeAwardPageUrl(achievementUrl, languageCode),
                    null,
                    ct, reportBlockedPage: reportBlockedPage, allowVerification: allowVerification).ConfigureAwait(false);
                if (languageCode != null && !(achievements?.Count > 0))
                {
                    achievements = await _apiClient.FetchAchievementsAsync(achievementUrl, null, ct,
                        reportBlockedPage: reportBlockedPage, allowVerification: allowVerification).ConfigureAwait(false);
                }

                if (achievements == null || achievements.Count == 0)
                {
                    _logger?.Debug($"No achievements found for Exophase slug: {sourceGameId}");
                    return null;
                }

                // Manual linking uses Exophase only as a schema/text source.
                // ManualAchievementsProvider applies stored unlock state and manual-provider rarity rules later.
                foreach (var achievement in achievements)
                {
                    if (achievement == null)
                    {
                        continue;
                    }

                    achievement.Unlocked = false;
                    achievement.UnlockTimeUtc = null;
                }

                return achievements;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex) when (!(ex is ExophaseApiClient.AwardPageBlockedException))
            {
                _logger?.Error(ex, $"Failed to fetch Exophase achievements from slug: {sourceGameId}");
                return null;
            }
        }

        public string ResolveProviderPlatformKey(string sourceGameId) =>
            ResolveProviderPlatformKeyFromSlug(sourceGameId);

        /// <summary>
        /// Resolves the display platform provider key from an Exophase game slug
        /// (e.g. "shogun-showdown-steam" resolves to "Steam"). Returns null when the
        /// slug carries no recognizable platform token.
        /// </summary>
        internal static string ResolveProviderPlatformKeyFromSlug(string sourceGameId)
        {
            var platformSlug = ExophaseFriendPlatformMatcher.ExtractPlatformSlugFromGameSlug(sourceGameId);
            return ExophaseFriendPlatformMatcher.ResolveProviderPlatformKey(platformSlug);
        }
    }
}
