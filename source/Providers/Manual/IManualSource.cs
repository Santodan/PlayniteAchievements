using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using PlayniteAchievements.Models.Achievements;
using PlayniteAchievements.Providers;

namespace PlayniteAchievements.Providers.Manual
{
    /// <summary>
    /// Search result from a manual achievement source (e.g., Steam Store).
    /// </summary>
    public class ManualGameSearchResult
    {
        /// <summary>
        /// Unique identifier in the source system (e.g., Steam AppID).
        /// </summary>
        public string SourceGameId { get; set; }

        /// <summary>
        /// Display name of the game.
        /// </summary>
        public string Name { get; set; }

        /// <summary>
        /// URL to the game's icon or capsule image.
        /// </summary>
        public string IconUrl { get; set; }

        /// <summary>
        /// Indicates if this game has achievements in the source system.
        /// </summary>
        public bool HasAchievements { get; set; }

        /// <summary>
        /// Optional platform display string (e.g., "Steam, PS4" for Exophase results).
        /// </summary>
        public string Platforms { get; set; }

        /// <summary>
        /// Optional release region display string (e.g., "Europe" for an Exophase regional page).
        /// </summary>
        public string Region { get; set; }
    }

    /// <summary>
    /// A manual source that reads a game id or address typed into a search box, and can tell the
    /// game an id names.
    /// </summary>
    public interface IManualSourceGameLookup
    {
        /// <summary>The source game id <paramref name="text"/> names; null when it names none.</summary>
        string TryParseGameId(string text);

        /// <summary>The game an id names, with its name when the source can tell; null otherwise.</summary>
        Task<ManualGameSearchResult> DescribeGameAsync(string sourceGameId, string language, CancellationToken ct);

        /// <summary>The web address of the game's page on the source; null when the id names none.</summary>
        string GamePageUrl(string sourceGameId);
    }

    /// <summary>
    /// Abstraction interface for manual achievement sources.
    /// Implementations provide search and achievement fetch capabilities for different platforms.
    /// </summary>
    public interface IManualSource
    {
        /// <summary>
        /// Unique key identifying this source (e.g., "Steam", "Exophase").
        /// </summary>
        string SourceKey { get; }

        /// <summary>
        /// Display name for this source (localized).
        /// </summary>
        string SourceName { get; }

        /// <summary>
        /// Gets whether this manual source has valid authentication credentials configured.
        /// Sources that only require static configuration (for example an API key) return
        /// credential presence only. Sources with live web auth also expose AuthSession.
        /// </summary>
        bool IsAuthenticated { get; }

        /// <summary>
        /// Gets the source-owned auth session manager when this source supports live auth probing.
        /// Sources with no external session auth return null.
        /// </summary>
        ISessionManager AuthSession { get; }

        /// <summary>
        /// Searches for games in the source system.
        /// </summary>
        /// <param name="query">Search query (game name).</param>
        /// <param name="language">Language code for results (e.g., "english").</param>
        /// <param name="ct">Cancellation token.</param>
        /// <returns>List of search results, empty if none found; a source may return null when the search failed.</returns>
        Task<List<ManualGameSearchResult>> SearchGamesAsync(string query, string language, CancellationToken ct);

        /// <summary>
        /// Fetches achievements for a game from the source system.
        /// </summary>
        /// <param name="sourceGameId">The source game ID (e.g., Steam AppID).</param>
        /// <param name="language">Language code for achievement text.</param>
        /// <param name="sourceGameId">Output: the source game ID.</param>
        /// <param name="gameName">Output: the game name from the source system.</param>
        /// <param name="ct">Cancellation token.</param>
        /// <returns>List of AchievementDetail objects with Unlocked=false and UnlockTimeUtc=null, or null if error.</returns>
        Task<List<AchievementDetail>> GetAchievementsAsync(string sourceGameId, string language, CancellationToken ct);

        /// <summary>
        /// Derives the display platform provider key for a linked game (e.g. "Steam", "PSN").
        /// Returns null when the platform cannot be resolved; the game then displays as Manual.
        /// </summary>
        /// <param name="sourceGameId">The source game ID (e.g., Steam AppID or Exophase slug).</param>
        string ResolveProviderPlatformKey(string sourceGameId);
    }
}
