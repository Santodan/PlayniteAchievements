using System;
using System.Collections.Generic;
using System.Linq;
using PlayniteAchievements.Models.Achievements;
using PlayniteAchievements.Models.Friends;
using PlayniteAchievements.Services.Achievements;
using SqlNado;

namespace PlayniteAchievements.Services.Database
{
    internal sealed class DefinitionCategoryBackfill
    {
        public long DefinitionId { get; set; }
        public string Category { get; set; }
        public string Tags { get; set; }
        public string CategoryKind { get; set; }
    }

    internal static class SqlNadoCacheBehavior
    {
        // Santodan-Fork: Local keeps earned rows unlocked, so the stored count follows the rows,
        // not the payload. The id must go in an argument array: a lone long binds as
        // ExecuteScalar's default value and the count comes back 0.
        public static long SyncUnlockedCountFromRows(SQLiteDatabase db, long userProgressId)
        {
            var actualUnlockedCount = db.ExecuteScalar<long>(
                "SELECT COUNT(1) FROM UserAchievements WHERE UserGameProgressId = ? AND Unlocked = 1;",
                new object[] { userProgressId });
            db.ExecuteNonQuery(
                "UPDATE UserGameProgress SET AchievementsUnlocked = ? WHERE Id = ?;",
                actualUnlockedCount,
                userProgressId);
            return actualUnlockedCount;
        }

        // Rarity is the one definition field a provider can fail to learn without saying so. The tier
        // is derived from the global percent, and RarityTier's default is Common, so an incoming
        // "no percent plus Common" is indistinguishable from "never filled in" - which is exactly what
        // a payload looks like when its rarity source is unavailable, as when Data for Azeroth serves
        // its bot check instead of World of Warcraft percentages. Writing that over stored rarity
        // relabels every achievement Common, so the stored values win instead.
        //
        // Providers that genuinely assert a tier without a percent still overwrite freely, because
        // their tier is not the default: GameJolt derives one from trophy difficulty.
        public static bool ShouldKeepStoredRarity(
            double? incomingPercent,
            RarityTier incomingRarity,
            double? storedPercent,
            string storedRarity)
        {
            var incomingIsUnknown = !incomingPercent.HasValue && incomingRarity == RarityTier.Common;
            if (!incomingIsUnknown)
            {
                return false;
            }

            var storedHasRarity = storedPercent.HasValue ||
                (!string.IsNullOrWhiteSpace(storedRarity) &&
                 !string.Equals(storedRarity.Trim(), RarityTier.Common.ToString(), StringComparison.OrdinalIgnoreCase));

            return storedHasRarity;
        }

        // The stored state a current-user save of cacheKey writes, as text: every column, except the
        // LastUpdatedUtc and UpdatedUtc stamps, of the progress rows with that key, their users,
        // their games and the Playnite game's, those games' definitions and metadata layers, and
        // the progress rows' unlocks. Equal readings before and after a save mean it changed
        // nothing a reader sees.
        public static string SavedGameState(SQLiteDatabase db, string cacheKey, string playniteGameId)
        {
            const string games = "SELECT GameId FROM UserGameProgress WHERE CacheKey = ?1 UNION SELECT Id FROM Games WHERE PlayniteGameId = ?2";
            var scopes = new[]
            {
                ("UserGameProgress", "CacheKey = ?1"),
                ("Users", "Id IN (SELECT UserId FROM UserGameProgress WHERE CacheKey = ?1)"),
                ("Games", "Id IN (" + games + ")"),
                ("PlatformDefinitions", "GameId IN (" + games + ")"),
                ("AchievementMetadataLayer", "AchievementDefinitionId IN (SELECT Id FROM PlatformDefinitions WHERE GameId IN (" + games + "))"),
                ("UserAchievements", "UserGameProgressId IN (SELECT Id FROM UserGameProgress WHERE CacheKey = ?1)")
            };
            return string.Join("\n", scopes.Select(scope =>
            {
                var args = scope.Item2.Contains("?2")
                    ? new object[] { cacheKey, (object)playniteGameId ?? DBNull.Value }
                    : new object[] { cacheKey };
                var columns = db.LoadRows("PRAGMA table_info(" + scope.Item1 + ");")
                    .Select(row => (string)row["name"])
                    .Where(name => name != "LastUpdatedUtc" && name != "UpdatedUtc")
                    .Select(name => "quote(" + name + ")");
                return db.ExecuteScalar<string>(
                    "SELECT group_concat(" + string.Join(" || ',' || ", columns) + ", char(10)) FROM (SELECT * FROM " +
                    scope.Item1 + " WHERE " + scope.Item2 + " ORDER BY rowid);",
                    args);
            }));
        }

        // Readers take the newest of the current user's progress rows for a Playnite game, by
        // LastUpdatedUtc, so with several a save that only moves that stamp can change what they read.
        public static bool HasSeveralCurrentUserProgressRows(SQLiteDatabase db, string playniteGameId) =>
            playniteGameId != null && db.ExecuteScalar<long>(
                @"SELECT COUNT(*) FROM UserGameProgress up
                  INNER JOIN Users u ON u.Id = up.UserId AND u.IsCurrentUser = 1
                  INNER JOIN Games g ON g.Id = up.GameId
                  WHERE g.PlayniteGameId = ?;",
                new object[] { playniteGameId }) > 1;

        // Game-level companion to ShouldKeepStoredRarity. A write without a source (a re-save of
        // loaded data, a legacy import) keeps the stored one, and an incoming None does not
        // overwrite a stored Tier or Percent: the definition upsert keeps those achievements'
        // stored rarity in that case, so the game must keep saying it has some.
        public static RaritySource? ResolveRaritySourceToWrite(RaritySource? incoming, string stored)
        {
            var storedSource = ParseRaritySource(stored);
            if (!incoming.HasValue)
            {
                return storedSource;
            }

            if (incoming.Value == RaritySource.None &&
                storedSource.HasValue &&
                storedSource.Value != RaritySource.None)
            {
                return storedSource;
            }

            return incoming;
        }

        public static RaritySource? ParseRaritySource(string value)
        {
            return !string.IsNullOrWhiteSpace(value) &&
                   Enum.TryParse(value.Trim(), ignoreCase: true, out RaritySource parsed) &&
                   Enum.IsDefined(typeof(RaritySource), parsed)
                ? parsed
                : (RaritySource?)null;
        }

        /// <summary>A stored data-layer mask; null stays null (not refreshed since the column existed).</summary>
        public static Models.Tagging.CustomizationArea? ParseFieldMask(long? value) =>
            value.HasValue ? (Models.Tagging.CustomizationArea)value.Value : (Models.Tagging.CustomizationArea?)null;

        public static long? FieldMaskToDb(Models.Tagging.CustomizationArea? value) =>
            value.HasValue ? (long)value.Value : (long?)null;

        // Computes category backfills for a mapped friend proxy row: a fetched definition's
        // Category, Tags and CategoryKind only fill existing rows still holding the Default
        // placeholder or blank, matched by ApiName. Rows a user scan already categorized are never changed,
        // keeping the mapped current-user schema canonical.
        public static List<DefinitionCategoryBackfill> ComputeDefinitionCategoryBackfills(
            IReadOnlyList<(long Id, string ApiName, string Category, string Tags, string CategoryKind)> existingDefinitions,
            IEnumerable<AchievementDetail> achievements)
        {
            var result = new List<DefinitionCategoryBackfill>();
            if (existingDefinitions == null || existingDefinitions.Count == 0 || achievements == null)
            {
                return result;
            }

            var incomingByApiName = new Dictionary<string, AchievementDetail>(StringComparer.OrdinalIgnoreCase);
            foreach (var achievement in achievements)
            {
                var incomingApiName = achievement?.ApiName?.Trim();
                if (!string.IsNullOrWhiteSpace(incomingApiName) && !incomingByApiName.ContainsKey(incomingApiName))
                {
                    incomingByApiName[incomingApiName] = achievement;
                }
            }

            foreach (var existing in existingDefinitions)
            {
                var apiName = existing.ApiName?.Trim();
                if (string.IsNullOrWhiteSpace(apiName) ||
                    existing.Id <= 0 ||
                    !incomingByApiName.TryGetValue(apiName, out var incoming))
                {
                    continue;
                }

                // Provider label first, for the reason the definition upsert gives: this table is
                // provider data, and a hydrated payload carries the user's assignment in Category.
                var incomingCategory = AchievementCategoryHelper.NormalizeCategoryOrDefault(
                    incoming.ProviderCategory ?? incoming.Category);
                var incomingTags = AchievementTagHelper.Normalize(incoming.ProviderTags ?? incoming.Tags);
                var incomingKind = CategoryKindHelper.Normalize(incoming.ProviderCategoryKind ?? incoming.CategoryKind);
                var fillCategory = !IsDefaultCategoryValue(incomingCategory) && IsDefaultCategoryValue(existing.Category);
                var fillTags = incomingTags != null && string.IsNullOrWhiteSpace(existing.Tags);
                var fillKind = incomingKind != null && string.IsNullOrWhiteSpace(existing.CategoryKind);
                if (!fillCategory && !fillTags && !fillKind)
                {
                    continue;
                }

                result.Add(new DefinitionCategoryBackfill
                {
                    DefinitionId = existing.Id,
                    Category = fillCategory ? incomingCategory : existing.Category,
                    Tags = fillTags ? incomingTags : existing.Tags,
                    CategoryKind = fillKind ? incomingKind : existing.CategoryKind
                });
            }

            return result;
        }

        // Blank and the "Default" placeholder both mean "no category assigned".
        public static bool IsDefaultCategoryValue(string value)
        {
            var normalized = (value ?? string.Empty).Trim();
            return normalized.Length == 0 ||
                   string.Equals(
                       normalized,
                       AchievementCategoryHelper.DefaultCategoryLabel,
                       StringComparison.OrdinalIgnoreCase);
        }

        // Builds fallback achievement definitions from a friend unlock scrape, used only when a game has
        // no cached definitions. Requires a stable ApiName plus a display name; rows a provider could only
        // key as unlock-status (no ApiName/name) are skipped and duplicate ApiNames are collapsed, so this
        // seeds nothing for providers that do not carry definition-quality data in their scrape.
        // Unlock rows sourced from the Exophase earned-awards JSON endpoint carry only stable keys
        // ("exophase:{id}" plus the platform-native ProviderNativeKey) and no display text; they can
        // match definitions solely by key.
        public static bool RowsRequireStableKeyedDefinitions(IReadOnlyList<FriendAchievementRow> rows)
        {
            return rows != null &&
                   rows.Count > 0 &&
                   rows.All(row => row?.ApiName?.StartsWith("exophase:", StringComparison.OrdinalIgnoreCase) == true &&
                                   string.IsNullOrWhiteSpace(row.DisplayName));
        }

        // Legacy display-derived Exophase keys ("exophase_...") mean the game's definitions are
        // still awaiting the stable-id migration; stable-keyed unlock rows cannot match them and
        // must defer. Definitions keyed by another provider's scheme (Steam apinames, PSN trophy
        // keys) are NOT migration-pending — those saves proceed and match via the native-key bridge.
        public static bool HasLegacyExophaseKeyedDefinitions(IEnumerable<string> definitionApiNames)
        {
            return definitionApiNames != null &&
                   definitionApiNames.Any(apiName =>
                       apiName?.StartsWith("exophase_", StringComparison.OrdinalIgnoreCase) == true);
        }

        // Native-key bridge: an aggregator unlock row carries the platform's native achievement key
        // (Exophase /earned canonical_id). Definitions written by the platform's own provider may use
        // that key verbatim (Steam: ApiName == apiname).
        public static bool MatchesNativeKey(string definitionApiName, string nativeKey)
        {
            var definition = definitionApiName?.Trim();
            var native = nativeKey?.Trim();
            return !string.IsNullOrEmpty(definition) &&
                   !string.IsNullOrEmpty(native) &&
                   string.Equals(definition, native, StringComparison.OrdinalIgnoreCase);
        }

        // Group-qualified native-key form: PSN definitions are keyed "{group}:{trophyId}" (group
        // "default" when blank) while Exophase's canonical_id for PSN is the bare trophy id, so the
        // bridge matches on the "{id}" segment. "exophase:{id}" is the aggregator's own scheme, never
        // a group-qualified native key, and is excluded. Adjust here if live PSN canonical_id data
        // shows a different shape.
        public static bool MatchesGroupQualifiedNativeKey(string definitionApiName, string nativeKey)
        {
            var definition = definitionApiName?.Trim();
            var native = nativeKey?.Trim();
            if (string.IsNullOrEmpty(definition) || string.IsNullOrEmpty(native))
            {
                return false;
            }

            var separatorIndex = definition.LastIndexOf(':');
            if (separatorIndex <= 0 || separatorIndex >= definition.Length - 1)
            {
                return false;
            }

            var group = definition.Substring(0, separatorIndex);
            if (string.Equals(group, "exophase", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            var idSegment = definition.Substring(separatorIndex + 1);
            return string.Equals(idSegment, native, StringComparison.OrdinalIgnoreCase);
        }

        public static List<AchievementDetail> BuildDefinitionsFromFriendRows(IEnumerable<FriendAchievementRow> rows)
        {
            var result = new List<AchievementDetail>();
            if (rows == null)
            {
                return result;
            }

            var seenApiNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var row in rows)
            {
                if (row == null || string.IsNullOrWhiteSpace(row.ApiName) || string.IsNullOrWhiteSpace(row.DisplayName))
                {
                    continue;
                }

                var apiName = row.ApiName.Trim();
                if (!seenApiNames.Add(apiName))
                {
                    continue;
                }

                result.Add(new AchievementDetail
                {
                    ApiName = apiName,
                    DisplayName = row.DisplayName,
                    Description = row.Description,
                    UnlockedIconPath = FirstNonBlank(row.UnlockedIconUrl, row.IconUrl),
                    LockedIconPath = FirstNonBlank(row.LockedIconUrl, row.IconUrl, row.UnlockedIconUrl),
                    Points = row.Points,
                    ScaledPoints = row.ScaledPoints,
                    Category = row.Category,
                    Tags = row.Tags,
                    CategoryKind = row.CategoryKind,
                    TrophyType = row.TrophyType,
                    Hidden = row.Hidden,
                    IsCapstone = row.IsCapstone ||
                        string.Equals(row.TrophyType?.Trim(), "platinum", StringComparison.OrdinalIgnoreCase),
                    GlobalPercentUnlocked = row.GlobalPercentUnlocked,
                    Rarity = row.Rarity ?? RarityTier.Common,
                    ProgressDenom = row.ProgressDenom
                });
            }

            return result;
        }

        private static string FirstNonBlank(params string[] values)
        {
            return values?.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
        }

        public static bool ShouldPruneStaleDefinitions(
            int existingDefinitionCount,
            int incomingDefinitionCount,
            bool authoritativeSource)
        {
            return incomingDefinitionCount > 0 &&
                   (authoritativeSource || incomingDefinitionCount >= existingDefinitionCount);
        }

        public static List<long> ComputeStaleDefinitionIds(
            IDictionary<string, long> existingDefinitionIdsByApiName,
            IEnumerable<string> incomingApiNames)
        {
            var staleIds = new List<long>();
            if (existingDefinitionIdsByApiName == null || existingDefinitionIdsByApiName.Count == 0)
            {
                return staleIds;
            }

            var desired = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (incomingApiNames != null)
            {
                foreach (var apiName in incomingApiNames)
                {
                    var normalized = apiName?.Trim();
                    if (!string.IsNullOrWhiteSpace(normalized))
                    {
                        desired.Add(normalized);
                    }
                }
            }

            foreach (var pair in existingDefinitionIdsByApiName)
            {
                var apiName = pair.Key?.Trim();
                if (string.IsNullOrWhiteSpace(apiName) || desired.Contains(apiName))
                {
                    continue;
                }

                if (pair.Value > 0)
                {
                    staleIds.Add(pair.Value);
                }
            }

            return staleIds;
        }

        public static bool ShouldMarkLegacyImportDone(
            int parseFailedCount,
            int dbWriteFailedCount,
            int remainingFileCount)
        {
            return parseFailedCount <= 0 &&
                   dbWriteFailedCount <= 0 &&
                   remainingFileCount <= 0;
        }

        public static bool ShouldFallbackToProviderGameIdLookup(
            string providerKey,
            string playniteGameId,
            long? providerGameId)
        {
            if (!providerGameId.HasValue || providerGameId.Value <= 0)
            {
                return false;
            }

            if (!string.IsNullOrWhiteSpace(playniteGameId))
            {
                return false;
            }

            return true;
        }

        public static bool IsRetroAchievementsProvider(string providerKey)
        {
            return !string.IsNullOrWhiteSpace(providerKey) &&
                   string.Equals(providerKey.Trim(), "RetroAchievements", StringComparison.OrdinalIgnoreCase);
        }

        public static bool CanReclaimExophaseProxy(string incomingProviderKey)
        {
            var incomingProvider = NormalizeProviderKey(incomingProviderKey);

            if (string.IsNullOrWhiteSpace(incomingProvider))
            {
                return false;
            }

            return !string.Equals(incomingProvider, "Exophase", StringComparison.OrdinalIgnoreCase) &&
                   !string.Equals(incomingProvider, "Manual", StringComparison.OrdinalIgnoreCase) &&
                   !string.Equals(incomingProvider, "Unmapped", StringComparison.OrdinalIgnoreCase);
        }

        public static bool ComputeIsCompleted(
            bool providerIsCompleted,
            int unlockedCount,
            int totalCount,
            bool markerUnlocked)
        {
            if (providerIsCompleted || markerUnlocked)
            {
                return true;
            }

            return totalCount > 0 && unlockedCount >= totalCount;
        }

        private static string NormalizeProviderKey(string providerKey)
        {
            return string.IsNullOrWhiteSpace(providerKey)
                ? null
                : providerKey.Trim();
        }
    }
}
