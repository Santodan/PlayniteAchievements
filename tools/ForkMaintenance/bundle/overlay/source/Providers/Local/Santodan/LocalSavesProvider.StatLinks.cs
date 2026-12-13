using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using PlayniteAchievements.Providers.Steam;
using PlayniteAchievements.Providers.Steam.Models;

namespace PlayniteAchievements.Providers.Local
{
    // Stat-driven achievements: CODEX/RUNE ([UserStats]) and OnlineFix ([Stats]) keep counters in a
    // Stats.ini, and OnlineFix leaves its Achievements.ini empty (#97). Which counter drives which
    // achievement comes from, in order (AWN statProgress.js):
    //  1. the Steam client's appcache schema or the install's GBE steam_settings achievements.json;
    //  2. the links saved the last time (1) was readable, so they outlive the Steam client;
    //  3. Nemirtingas' games-infos-datas (stats_thresholds), the source AWN uses without Steam;
    //  4. inference from Steam's keyless counter goals (GetGameAchievements max_progress) and the
    //     stat names in the file: "<prefix>_<achievement api name>" as AWN does, or, when the
    //     stats and the counter achievements are both numbered series (stat_N / ACHIEVEMENT_N in
    //     Forza Horizon 6), the same number.
    public partial class LocalSavesProvider
    {
        private static readonly object AwnStatLinkCacheLock = new object();
        private static readonly TimeSpan AwnStatLinkCommunityRetry = TimeSpan.FromDays(3);
        private static readonly TimeSpan AwnStatLinkCountersRetry = TimeSpan.FromDays(7);

        private sealed class AwnStatLinkCache
        {
            public int Version = 1;
            public int AppId;
            public string Source;
            public Dictionary<string, AwnStatLink> Links = new Dictionary<string, AwnStatLink>(StringComparer.OrdinalIgnoreCase);
            public DateTime? CommunityCheckedUtc;
            public Dictionary<string, int> Counters = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            public DateTime? CountersCheckedUtc;
        }

        // Every Stats.ini that may hold counters for this save: beside each achievements.ini, in the
        // resolved folder itself and in its OnlineFix "Stats" subfolder.
        internal static List<string> FindAwnStatsFiles(IEnumerable<string> iniPaths, string localFolderPath)
        {
            var directories = new List<string>();
            foreach (var path in iniPaths ?? Enumerable.Empty<string>())
            {
                if (string.Equals(Path.GetFileName(path), "achievements.ini", StringComparison.OrdinalIgnoreCase))
                {
                    directories.Add(Path.GetDirectoryName(path));
                }
            }

            if (!string.IsNullOrWhiteSpace(localFolderPath))
            {
                var folder = File.Exists(localFolderPath) ? Path.GetDirectoryName(localFolderPath) : localFolderPath;
                if (!string.IsNullOrWhiteSpace(folder))
                {
                    directories.Add(folder);
                    directories.Add(Path.Combine(folder, "Stats"));
                }
            }

            var files = new List<string>();
            foreach (var directory in directories.Where(d => !string.IsNullOrWhiteSpace(d)).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    var path = Path.Combine(directory, "Stats.ini");
                    if (File.Exists(path) && !files.Contains(path, StringComparer.OrdinalIgnoreCase))
                    {
                        files.Add(path);
                    }
                }
                catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException || ex is PathTooLongException)
                {
                }
            }

            return files;
        }

        internal static Dictionary<string, double> ReadAwnStatValues(IEnumerable<string> statsFiles, Action<string> log = null)
        {
            var stats = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            foreach (var statsPath in statsFiles ?? Enumerable.Empty<string>())
            {
                try
                {
                    var sections = ReadAwnIniSections(File.ReadLines(statsPath).Take(20000));
                    foreach (var sectionName in new[] { "UserStats", "Stats" })
                    {
                        if (!sections.TryGetValue(sectionName, out var values))
                        {
                            continue;
                        }

                        foreach (var pair in values)
                        {
                            if (double.TryParse(pair.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) &&
                                !double.IsNaN(number) && !double.IsInfinity(number))
                            {
                                stats[pair.Key] = number;
                            }
                        }
                    }
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    log?.Invoke($"AWN STATS READ ERROR: file={statsPath} msg={ex.Message}");
                }
            }

            return stats;
        }

        private async Task<Dictionary<string, LocalEntry>> ApplyAwnStatProgressAsync(
            Dictionary<string, LocalEntry> entries,
            IReadOnlyList<string> statsFiles,
            int appId,
            Playnite.SDK.Models.Game game,
            SchemaAndPercentages steamSchema)
        {
            if (entries == null || statsFiles == null || statsFiles.Count == 0)
            {
                return entries;
            }

            var stats = ReadAwnStatValues(statsFiles, Log);
            if (stats.Count == 0)
            {
                return entries;
            }

            var resolved = await ResolveAwnStatLinksAsync(appId, game, steamSchema, stats.Keys.ToList()).ConfigureAwait(false);
            var links = resolved.Links;
            var applied = 0;
            foreach (var link in links)
            {
                if (!stats.TryGetValue(link.Value.StatName, out var raw))
                {
                    continue;
                }

                // A stat keeps counting past the goal: cap it there.
                var value = ClampToInt((long)Math.Round(link.Value.Maximum > 0 ? Math.Min(raw, link.Value.Maximum) : raw));
                entries.TryGetValue(link.Key, out var entry);
                if (!entry.progress.HasValue || value > entry.progress.Value)
                {
                    entry.progress = value;
                }

                if (!(entry.max_progress > 0) && link.Value.Maximum > 0)
                {
                    entry.max_progress = link.Value.Maximum;
                }

                if (!entry.earned && link.Value.Maximum > 0 && value >= link.Value.Maximum)
                {
                    entry.earned = true;
                }

                entries[link.Key] = entry;
                applied++;
            }

            Log($"AWN STAT PROGRESS: appId={appId} files={string.Join("|", statsFiles)} stats={stats.Count} links={links.Count} source={resolved.Source ?? "none"} applied={applied}");
            return entries;
        }

        private async Task<(Dictionary<string, AwnStatLink> Links, string Source)> ResolveAwnStatLinksAsync(
            int appId,
            Playnite.SDK.Models.Game game,
            SchemaAndPercentages steamSchema,
            IReadOnlyCollection<string> statNames)
        {
            var links = GetAwnStatLinks(appId, game);
            var source = links.Count > 0 ? "steam" : null;
            if (appId <= 0)
            {
                return (links, source);
            }

            var cache = LoadAwnStatLinkCache(appId);
            var cacheChanged = false;
            if (links.Count > 0)
            {
                // Keep what the client gave: the appcache file goes away with the Steam install.
                if (!SameAwnStatLinks(cache.Links, links))
                {
                    cache.Links = new Dictionary<string, AwnStatLink>(links, StringComparer.OrdinalIgnoreCase);
                    cache.Source = "steam";
                    cacheChanged = true;
                }
            }
            else if (cache.Links.Count > 0)
            {
                links = new Dictionary<string, AwnStatLink>(cache.Links, StringComparer.OrdinalIgnoreCase);
                source = "saved-" + (cache.Source ?? "links");
            }

            if (UnlinkedAwnStats(statNames, links).Count > 0 &&
                links.Count == 0 &&
                (!cache.CommunityCheckedUtc.HasValue || DateTime.UtcNow - cache.CommunityCheckedUtc.Value > AwnStatLinkCommunityRetry) &&
                await CanUseLocalSchemaNetworkAsync().ConfigureAwait(false))
            {
                var community = await FetchGamesInfosDatasStatLinksAsync(appId).ConfigureAwait(false);
                if (community != null)
                {
                    cache.CommunityCheckedUtc = DateTime.UtcNow;
                    cacheChanged = true;
                    if (community.Count > 0)
                    {
                        links = community;
                        source = "games-infos-datas";
                        cache.Links = new Dictionary<string, AwnStatLink>(community, StringComparer.OrdinalIgnoreCase);
                        cache.Source = source;
                    }
                }
            }

            var unlinked = UnlinkedAwnStats(statNames, links);
            if (unlinked.Count > 0)
            {
                var counters = CounterGoalsFromSchema(steamSchema);
                if (counters.Count > 0)
                {
                    if (!SameAwnCounters(cache.Counters, counters))
                    {
                        cache.Counters = counters;
                        cacheChanged = true;
                    }
                }
                else if (cache.Counters.Count > 0)
                {
                    counters = cache.Counters;
                }
                else if ((!cache.CountersCheckedUtc.HasValue || DateTime.UtcNow - cache.CountersCheckedUtc.Value > AwnStatLinkCountersRetry) &&
                    await CanUseLocalSchemaNetworkAsync().ConfigureAwait(false))
                {
                    var fetched = await FetchSteamCounterGoalsAsync(appId).ConfigureAwait(false);
                    if (fetched != null)
                    {
                        counters = fetched;
                        cache.Counters = fetched;
                        cache.CountersCheckedUtc = DateTime.UtcNow;
                        cacheChanged = true;
                    }
                }

                var allNames = (steamSchema?.Achievements ?? new List<SchemaAchievement>())
                    .Select(a => a?.Name)
                    .Where(n => !string.IsNullOrWhiteSpace(n))
                    .Concat(counters.Keys)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();
                var inferred = AwnStatLinkInference.Infer(counters, allNames, unlinked, links);
                if (inferred.Count > 0)
                {
                    foreach (var pair in inferred)
                    {
                        links[pair.Key] = pair.Value;
                    }

                    source = source == null ? "inferred" : source + "+inferred";
                }
            }

            if (cacheChanged)
            {
                SaveAwnStatLinkCache(appId, cache);
            }

            return (links, source);
        }

        private static List<string> UnlinkedAwnStats(IEnumerable<string> statNames, Dictionary<string, AwnStatLink> links)
        {
            var linked = new HashSet<string>(links.Values.Select(l => l.StatName), StringComparer.OrdinalIgnoreCase);
            return (statNames ?? Enumerable.Empty<string>()).Where(s => !string.IsNullOrWhiteSpace(s) && !linked.Contains(s)).ToList();
        }

        private static Dictionary<string, int> CounterGoalsFromSchema(SchemaAndPercentages schema)
        {
            var counters = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var achievement in schema?.Achievements ?? new List<SchemaAchievement>())
            {
                if (!string.IsNullOrWhiteSpace(achievement?.Name) && achievement.MaxProgress.HasValue && achievement.MaxProgress.Value >= 1)
                {
                    counters[achievement.Name] = AwnStatLinkInference.ToGoal(achievement.MaxProgress.Value);
                }
            }

            return counters;
        }

        // null when the repository could not be asked; empty when it has no counter for the game.
        private async Task<Dictionary<string, AwnStatLink>> FetchGamesInfosDatasStatLinksAsync(int appId)
        {
            var url = "https://raw.githubusercontent.com/Nemirtingas/games-infos-datas/main/steam/" +
                appId.ToString(CultureInfo.InvariantCulture) + "/achievements_db.json";
            try
            {
                using (var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10), MaxResponseContentBufferSize = 8 * 1024 * 1024 })
                using (var response = await client.GetAsync(url).ConfigureAwait(false))
                {
                    if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
                    {
                        return new Dictionary<string, AwnStatLink>(StringComparer.OrdinalIgnoreCase);
                    }

                    if (!response.IsSuccessStatusCode)
                    {
                        return null;
                    }

                    var json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    return AwnStatLinkInference.ParseGamesInfosDatas(json);
                }
            }
            catch (Exception ex) when (ex is HttpRequestException || ex is TaskCanceledException || ex is JsonException || ex is IOException)
            {
                Log($"AWN STAT LINKS FETCH ERROR: appId={appId} msg={ex.Message}");
                return null;
            }
        }

        // Steam's keyless GetGameAchievements names each counter achievement's goal, not its stat.
        private async Task<Dictionary<string, int>> FetchSteamCounterGoalsAsync(int appId)
        {
            try
            {
                using (var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) })
                using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20)))
                {
                    var result = await new SteamApiClient(http, _logger).GetGameSchemaAsync(null, appId, "english", timeout.Token).ConfigureAwait(false);
                    if (result == null || !result.IsOk)
                    {
                        return null;
                    }

                    return CounterGoalsFromSchema(result.Value);
                }
            }
            catch (Exception ex) when (ex is HttpRequestException || ex is TaskCanceledException || ex is OperationCanceledException || ex is JsonException)
            {
                Log($"AWN STAT COUNTERS FETCH ERROR: appId={appId} msg={ex.Message}");
                return null;
            }
        }

        private static string GetAwnStatLinkCachePath(int appId)
        {
            var dataRoot = PlayniteAchievementsPlugin.Instance?.GetPluginUserDataPath();
            return string.IsNullOrWhiteSpace(dataRoot)
                ? null
                : Path.Combine(dataRoot, "local_schema_cache", "stat_links", appId.ToString(CultureInfo.InvariantCulture) + ".json");
        }

        private static AwnStatLinkCache LoadAwnStatLinkCache(int appId)
        {
            var path = GetAwnStatLinkCachePath(appId);
            lock (AwnStatLinkCacheLock)
            {
                try
                {
                    if (path != null && File.Exists(path))
                    {
                        var cache = JsonConvert.DeserializeObject<AwnStatLinkCache>(File.ReadAllText(path));
                        if (cache != null && cache.Version == 1 && cache.AppId == appId)
                        {
                            cache.Links = new Dictionary<string, AwnStatLink>(
                                (cache.Links ?? new Dictionary<string, AwnStatLink>())
                                    .Where(p => !string.IsNullOrWhiteSpace(p.Key) && !string.IsNullOrWhiteSpace(p.Value?.StatName))
                                    .ToDictionary(p => p.Key, p => p.Value),
                                StringComparer.OrdinalIgnoreCase);
                            cache.Counters = new Dictionary<string, int>(cache.Counters ?? new Dictionary<string, int>(), StringComparer.OrdinalIgnoreCase);
                            return cache;
                        }
                    }
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is JsonException)
                {
                }
            }

            return new AwnStatLinkCache { AppId = appId };
        }

        private static void SaveAwnStatLinkCache(int appId, AwnStatLinkCache cache)
        {
            var path = GetAwnStatLinkCachePath(appId);
            if (path == null || cache == null)
            {
                return;
            }

            lock (AwnStatLinkCacheLock)
            {
                try
                {
                    cache.AppId = appId;
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    File.WriteAllText(path, JsonConvert.SerializeObject(cache, Formatting.Indented));
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                }
            }
        }

        private static bool SameAwnStatLinks(IReadOnlyDictionary<string, AwnStatLink> left, IReadOnlyDictionary<string, AwnStatLink> right)
        {
            if (left == null || right == null || left.Count != right.Count) return false;
            foreach (var pair in right)
            {
                if (!left.TryGetValue(pair.Key, out var other) || other == null ||
                    !string.Equals(other.StatName, pair.Value.StatName, StringComparison.OrdinalIgnoreCase) ||
                    other.Maximum != pair.Value.Maximum)
                {
                    return false;
                }
            }

            return true;
        }

        private static bool SameAwnCounters(IReadOnlyDictionary<string, int> left, IReadOnlyDictionary<string, int> right)
        {
            return left != null && right != null && left.Count == right.Count &&
                right.All(pair => left.TryGetValue(pair.Key, out var value) && value == pair.Value);
        }
    }
}
