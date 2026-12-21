using PlayniteAchievements.Common;
using PlayniteAchievements.Models;
using PlayniteAchievements.Models.Achievements;
using PlayniteAchievements.Models.Friends;
using PlayniteAchievements.Models.Settings;
using PlayniteAchievements.Services;
using PlayniteAchievements.Providers.Metadata;
using PlayniteAchievements.Providers.Steam;
using PlayniteAchievements.Services.Achievements;
using PlayniteAchievements.Services.Friends;
using PlayniteAchievements.Services.GameCustomData;
using PlayniteAchievements.Services.ProgressReporting;
using Playnite.SDK;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace PlayniteAchievements.Services.Images
{
    public sealed class FriendGameImageCacheResult
    {
        public string IconPath { get; set; }
        public string CoverPath { get; set; }

        public bool HasAnyPath =>
            !string.IsNullOrWhiteSpace(IconPath) ||
            !string.IsNullOrWhiteSpace(CoverPath);
    }

    /// <summary>
    /// Handles icon path resolution and local icon cache population for achievements.
    /// </summary>
    public class AchievementIconService
    {
        private sealed class AchievementIconRequest
        {
            public AchievementDetail Achievement { get; set; }
            public AchievementIconVariant Variant { get; set; }
            public string SourcePath { get; set; }
            public string TargetPath { get; set; }

            // When set, the resolved primary icon is normalized to a centered square on disk
            // (see ShouldForceSquareIcons). Locked variants copy the squared primary.
            public bool ForceSquare { get; set; }
        }

        // Xbox achievement art is 1920x1080 artwork rather than an icon; store it as a centered
        // square capped at MaxSquareIconDimension, for the Xbox provider's own icons and the Xbox
        // metadata source's alike. Keyed on the provider key string ("Xbox") to keep this Services
        // type free of a Providers reference (matches XboxDataProvider.ProviderKey and the Xbox
        // metadata branch's key).
        private const string XboxProviderKey = "Xbox";

        // The side of a forced-square icon, the size of PS5 trophy icons.
        private const int MaxSquareIconDimension = 512;

        private static bool ShouldForceSquareIcons(string providerKey) =>
            string.Equals(providerKey, XboxProviderKey, StringComparison.OrdinalIgnoreCase);

        private readonly DiskImageService _diskImageService;
        private readonly ManagedCustomIconService _managedCustomIconService;
        // An accessor rather than the PersistedSettings instance: CancelEdit replaces
        // that instance, and this service lives as long as the refresh runtime.
        private readonly Func<PersistedSettings> _settingsAccessor;
        private readonly ILogger _logger;

        public AchievementIconService(
            DiskImageService diskImageService,
            ManagedCustomIconService managedCustomIconService,
            Func<PersistedSettings> settingsAccessor,
            ILogger logger)
        {
            _diskImageService = diskImageService ?? throw new ArgumentNullException(nameof(diskImageService));
            _managedCustomIconService = managedCustomIconService ?? throw new ArgumentNullException(nameof(managedCustomIconService));
            _settingsAccessor = settingsAccessor ?? throw new ArgumentNullException(nameof(settingsAccessor));
            _logger = logger;
        }

        /// <summary>
        /// The stored file of the icon a metadata source gave an achievement (game id, ApiName), or
        /// null. Borrowed icons are kept only in the game's metadata source folders, so restoring a
        /// cleared override reads them through this.
        /// </summary>
        internal static Func<Guid, string, string> BorrowedIconPathAccessor { get; set; }

        private PersistedSettings Persisted => _settingsAccessor();

        public async Task PopulateAchievementIconCacheAsync(
            GameAchievementData data,
            CancellationToken cancel,
            Action<int, int> onIconProgress = null,
            bool forceRefreshExistingTargets = false)
        {
            await PopulateAchievementIconCacheAsync(
                    data,
                    null,
                    null,
                    cancel,
                    onIconProgress,
                    forceRefreshExistingTargets)
                .ConfigureAwait(false);
        }

        /// <summary>
        /// Deletes the cached icons of some of a game's achievements, so the next population
        /// downloads them again. Deleting leaves files that share a hard link untouched.
        /// </summary>
        public void DiscardCachedIcons(GameAchievementData data, IReadOnlyCollection<string> apiNames)
        {
            if (data?.Achievements == null || apiNames == null || apiNames.Count == 0)
            {
                return;
            }

            var gameId = ResolveGameId(data);
            var fileStems = AchievementIconCachePathBuilder.BuildFileStems(
                data.Achievements.Select(achievement => achievement?.ApiName));
            foreach (var apiName in apiNames)
            {
                if (!fileStems.TryGetValue(apiName.Trim(), out var fileStem))
                {
                    continue;
                }

                foreach (var variant in new[] { AchievementIconVariant.Unlocked, AchievementIconVariant.Locked })
                {
                    var path = _diskImageService.FindExistingAchievementIconCachePath(gameId, fileStem, variant);
                    if (path == null)
                    {
                        continue;
                    }

                    try
                    {
                        File.Delete(path);
                    }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                    {
                        _logger?.Debug(ex, $"Failed to delete the outdated icon '{path}'.");
                    }
                }
            }
        }

        public async Task PopulateAchievementIconCacheAsync(
            GameAchievementData data,
            IReadOnlyDictionary<string, string> unlockedOverrides,
            IReadOnlyDictionary<string, string> lockedOverrides,
            CancellationToken cancel,
            Action<int, int> onIconProgress = null,
            bool forceRefreshExistingTargets = false,
            ISet<string> forceOverrideApiNames = null,
            ISet<string> onlyApiNames = null)
        {
            if (data?.Achievements == null || data.Achievements.Count == 0)
            {
                return;
            }

            var useSeparateLockedIcons = GameCustomDataLookup.ShouldUseSeparateLockedIcons(data?.PlayniteGameId, Persisted);
            var gameId = ResolveGameId(data);
            // File names are chosen across the whole game so colliding names stay apart, even when
            // only some achievements are downloaded.
            var fileStems = AchievementIconCachePathBuilder.BuildFileStems(
                data.Achievements.Select(achievement => achievement?.ApiName));
            IReadOnlyList<AchievementDetail> targets = onlyApiNames == null
                ? (IReadOnlyList<AchievementDetail>)data.Achievements
                : data.Achievements
                    .Where(achievement => achievement?.ApiName != null && onlyApiNames.Contains(achievement.ApiName.Trim()))
                    .ToList();
            if (targets.Count == 0)
            {
                return;
            }

            // Normalize the effective icon sources once here so request building only downloads
            // the paths that can actually be used for display and persistence.
            await PrepareSourcePathsAsync(
                    targets,
                    fileStems,
                    gameId,
                    useSeparateLockedIcons,
                    unlockedOverrides,
                    lockedOverrides,
                    forceRefreshExistingTargets,
                    forceOverrideApiNames,
                    cancel)
                .ConfigureAwait(false);

            await PopulateAchievementIconsCoreAsync(
                    targets,
                    fileStems,
                    gameId,
                    buildLockedRequests: true,
                    forceRefreshExistingTargets: forceRefreshExistingTargets,
                    forceSquareIcons: ShouldForceSquareIcons(data?.ProviderKey),
                    reportInitialProgress: false,
                    resolveTargetPath: (achievement, fileStem, variant) =>
                        _diskImageService.GetAchievementIconCachePath(
                            gameId,
                            fileStem,
                            variant),
                    resolveUnlockedFallback: achievement => achievement.UnlockedIconPath,
                    resolveLockedPath: (achievement, finalUnlockedPath, resolvedLockedCandidate) =>
                        ResolveOwnedLockedPath(
                            achievement,
                            finalUnlockedPath,
                            resolvedLockedCandidate,
                            gameId,
                            useSeparateLockedIcons),
                    cancel: cancel,
                    onIconProgress: onIconProgress)
                .ConfigureAwait(false);
        }

        public async Task PopulateFriendAvatarIconCacheAsync(
            string providerKey,
            FriendIdentity friend,
            string previousAvatarUrl,
            CancellationToken cancel)
        {
            if (friend == null || string.IsNullOrWhiteSpace(friend.AvatarUrl))
            {
                return;
            }

            var relativePath = FriendImageCachePathBuilder.BuildAvatarRelativePath(
                providerKey,
                friend.ExternalUserId);
            var changed = !string.Equals(
                previousAvatarUrl,
                friend.AvatarUrl,
                StringComparison.OrdinalIgnoreCase);
            var path = await ResolveCacheRelativeImagePathAsync(
                    friend.AvatarUrl,
                    relativePath,
                    cancel: cancel,
                    forceRefreshExistingTarget: changed)
                .ConfigureAwait(false);
            if (!string.IsNullOrWhiteSpace(path))
            {
                friend.AvatarPath = path;
            }
        }

        public async Task PopulateFriendAchievementIconCacheAsync(
            FriendGameDefinition definition,
            CancellationToken cancel,
            Action<int, int> onIconProgress = null)
        {
            if (definition?.Achievements == null || definition.Achievements.Count == 0)
            {
                return;
            }

            var fileStems = AchievementIconCachePathBuilder.BuildFileStems(
                definition.Achievements.Select(achievement => achievement?.ApiName));

            // Friend achievement icons run through the same pipeline as owned achievements; only the
            // output location differs (friendgames/{provider}/{gameKey}), and friends never download
            // a separate locked icon (the locked look is derived from the unlocked one) or apply the
            // owned-only custom-icon overrides.
            await PopulateAchievementIconsCoreAsync(
                    definition.Achievements,
                    fileStems,
                    gameId: null,
                    buildLockedRequests: false,
                    forceRefreshExistingTargets: false,
                    forceSquareIcons: ShouldForceSquareIcons(definition.ProviderKey),
                    reportInitialProgress: true,
                    resolveTargetPath: (achievement, fileStem, variant) =>
                        _diskImageService.ResolveCacheRelativePath(
                            FriendImageCachePathBuilder.BuildGameImageRelativePath(
                                definition.ProviderKey,
                                definition.ProviderGameKey,
                                FriendImageCachePathBuilder.GetAchievementFileName(fileStem, variant))),
                    resolveUnlockedFallback: ResolveUnlockedSourcePath,
                    resolveLockedPath: (achievement, finalUnlockedPath, resolvedLockedCandidate) => finalUnlockedPath,
                    cancel: cancel,
                    onIconProgress: onIconProgress)
                .ConfigureAwait(false);

            // Achievements of a friend game that reuse one image become one file with a name each.
            await _diskImageService.LinkIdenticalFilesAsync(
                    new[]
                    {
                        _diskImageService.ResolveCacheRelativePath(
                            FriendImageCachePathBuilder.BuildGameFolderRelativePath(definition.ProviderKey, definition.ProviderGameKey))
                    },
                    $"friend game '{definition.ProviderKey}/{definition.ProviderGameKey}'",
                    cancel)
                .ConfigureAwait(false);
        }

        /// <summary>
        /// Downloads a metadata source's row icons into each list's shared folder, through the same
        /// pipeline as the game's own icons, and deletes the folder's files no row of the list uses
        /// any more. A list another game linked to it already saved is not downloaded again. Returns
        /// each row's icon paths: local where the file resolved, the row's own value where it did not.
        /// The rows themselves are left as they are, since a source can hand the same rows to
        /// several games in a run.
        /// </summary>
        internal async Task<IReadOnlyDictionary<AchievementDetail, (string Unlocked, string Locked)>> PopulateMetadataSourceIconCacheAsync(
            Guid gameId,
            string sourceKey,
            IReadOnlyList<MetadataSourceList> lists,
            bool forceRefreshExistingTargets,
            CancellationToken cancel)
        {
            var result = new Dictionary<AchievementDetail, (string Unlocked, string Locked)>();
            if (gameId == Guid.Empty || string.IsNullOrWhiteSpace(sourceKey) || lists == null)
            {
                return result;
            }

            var gameIdText = gameId.ToString("D");
            var usable = lists.Where(list => list?.Rows?.Count > 0 && !string.IsNullOrWhiteSpace(list.Id)).ToList();
            var folders = usable.Select(list => _diskImageService.ResolveCacheRelativePath(
                    AchievementIconCachePathBuilder.BuildMetadataListFolderRelativePath(sourceKey, list.Id)))
                .ToList();

            // The game's folder from before lists were shared names its files as a lone list's
            // folder does, so they move over rather than download again.
            if (usable.Count == 1)
            {
                MoveFiles(
                    _diskImageService.ResolveCacheRelativePath(
                        AchievementIconCachePathBuilder.BuildMetadataSourceFolderRelativePath(gameIdText, sourceKey)),
                    folders[0]);
            }

            for (var i = 0; i < usable.Count; i++)
            {
                var saved = await PopulateMetadataListIconCacheAsync(
                        gameIdText,
                        folders[i],
                        usable[i].Rows,
                        forceRefreshExistingTargets,
                        ShouldForceSquareIcons(sourceKey),
                        cancel)
                    .ConfigureAwait(false);
                foreach (var pair in saved.Where(pair => !result.ContainsKey(pair.Key)))
                {
                    result[pair.Key] = pair.Value;
                }
            }

            if (!cancel.IsCancellationRequested)
            {
                DeleteMetadataSourceIconCache(gameId, sourceKey);
            }

            return result;
        }

        private async Task<IReadOnlyDictionary<AchievementDetail, (string Unlocked, string Locked)>> PopulateMetadataListIconCacheAsync(
            string gameIdText,
            string folder,
            IEnumerable<AchievementDetail> rows,
            bool forceRefreshExistingTargets,
            bool forceSquareIcons,
            CancellationToken cancel)
        {
            var result = new Dictionary<AchievementDetail, (string Unlocked, string Locked)>();
            var copies = new Dictionary<AchievementDetail, AchievementDetail>();
            foreach (var row in rows.Where(row => row != null && !string.IsNullOrWhiteSpace(row.ApiName)))
            {
                if (!copies.ContainsKey(row))
                {
                    copies[row] = new AchievementDetail
                    {
                        ApiName = row.ApiName,
                        UnlockedIconPath = row.UnlockedIconPath,
                        LockedIconPath = row.LockedIconPath
                    };
                }
            }

            var achievements = copies.Values.ToList();
            var distinctLocked = new HashSet<AchievementDetail>(
                achievements.Where(row => HasDistinctLockedSource(row.UnlockedIconPath, row.LockedIconPath)));
            var fileStems = AchievementIconCachePathBuilder.BuildFileStems(achievements.Select(row => row.ApiName));

            await PopulateAchievementIconsCoreAsync(
                    achievements,
                    fileStems,
                    gameIdText,
                    buildLockedRequests: true,
                    forceRefreshExistingTargets: forceRefreshExistingTargets,
                    forceSquareIcons: forceSquareIcons,
                    reportInitialProgress: false,
                    resolveTargetPath: (achievement, fileStem, variant) => Path.Combine(
                        folder,
                        Path.GetFileName(AchievementIconCachePathBuilder.BuildRelativePath(gameIdText, fileStem, variant))),
                    resolveUnlockedFallback: achievement => achievement.UnlockedIconPath,
                    // A distinct locked icon that did not resolve keeps its address; one that was the
                    // unlocked icon follows the unlocked file.
                    resolveLockedPath: (achievement, finalUnlockedPath, resolvedLockedCandidate) =>
                        resolvedLockedCandidate ??
                        (distinctLocked.Contains(achievement) || string.IsNullOrWhiteSpace(achievement.LockedIconPath)
                            ? achievement.LockedIconPath
                            : finalUnlockedPath),
                    cancel: cancel,
                    onIconProgress: null)
                .ConfigureAwait(false);

            foreach (var pair in copies)
            {
                result[pair.Key] = (pair.Value.UnlockedIconPath, pair.Value.LockedIconPath);
            }

            if (!cancel.IsCancellationRequested)
            {
                DeleteUnusedFiles(folder, achievements.SelectMany(row => new[] { row.UnlockedIconPath, row.LockedIconPath }));

                // Rows that reuse one image become one file with a name per row.
                await _diskImageService.LinkIdenticalFilesAsync(new[] { folder }, $"list folder '{folder}'", cancel).ConfigureAwait(false);
            }

            return result;
        }

        /// <summary>
        /// Deletes a game's own folder of a metadata source's row icons, from before lists were
        /// shared. A list folder goes once no game uses it, by <see cref="DeleteUnusedMetadataListFolders"/>.
        /// </summary>
        public void DeleteMetadataSourceIconCache(Guid gameId, string sourceKey)
        {
            if (gameId == Guid.Empty || string.IsNullOrWhiteSpace(sourceKey))
            {
                return;
            }

            _diskImageService.DeleteCacheRelativeDirectory(
                AchievementIconCachePathBuilder.BuildMetadataSourceFolderRelativePath(gameId.ToString("D"), sourceKey));
        }

        /// <summary>
        /// Deletes every metadata list folder that holds none of <paramref name="usedIconPaths"/>,
        /// the icons the games' saved source lists point at.
        /// </summary>
        public void DeleteUnusedMetadataListFolders(IEnumerable<string> usedIconPaths)
        {
            var root = _diskImageService.ResolveCacheRelativePath(AchievementIconCachePathBuilder.BuildMetadataListsRootRelativePath());
            try
            {
                if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
                {
                    return;
                }

                var usedFolders = new HashSet<string>(
                    (usedIconPaths ?? Enumerable.Empty<string>())
                        .Where(path => !string.IsNullOrWhiteSpace(path) && !IsHttpIconPath(path))
                        .Select(path => Path.GetDirectoryName(Path.GetFullPath(path))),
                    StringComparer.OrdinalIgnoreCase);
                foreach (var sourceFolder in Directory.EnumerateDirectories(root).ToList())
                {
                    foreach (var listFolder in Directory.EnumerateDirectories(sourceFolder).ToList())
                    {
                        if (!usedFolders.Contains(Path.GetFullPath(listFolder)))
                        {
                            Directory.Delete(listFolder, recursive: true);
                        }
                    }

                    if (!Directory.EnumerateFileSystemEntries(sourceFolder).Any())
                    {
                        Directory.Delete(sourceFolder);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger?.Warn(ex, $"Failed to delete unused metadata list folders in '{root}'.");
            }
        }

        private void MoveFiles(string fromFolder, string toFolder)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(fromFolder) || !Directory.Exists(fromFolder))
                {
                    return;
                }

                Directory.CreateDirectory(toFolder);
                foreach (var file in Directory.EnumerateFiles(fromFolder).ToList())
                {
                    var target = Path.Combine(toFolder, Path.GetFileName(file));
                    if (!File.Exists(target))
                    {
                        File.Move(file, target);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger?.Debug(ex, $"Failed to move metadata source icons from '{fromFolder}' to '{toFolder}'.");
            }
        }

        private void DeleteUnusedFiles(string folder, IEnumerable<string> usedPaths)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
                {
                    return;
                }

                var used = new HashSet<string>(
                    usedPaths
                        .Where(path => !string.IsNullOrWhiteSpace(path) && !IsHttpIconPath(path))
                        .Select(Path.GetFullPath),
                    StringComparer.OrdinalIgnoreCase);
                foreach (var file in Directory.EnumerateFiles(folder).ToList())
                {
                    if (!used.Contains(Path.GetFullPath(file)))
                    {
                        File.Delete(file);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger?.Debug(ex, $"Failed to delete unused metadata source icons in '{folder}'.");
            }
        }

        public async Task<string> PopulateFriendGameIconCacheAsync(
            string providerKey,
            string providerGameKey,
            string sourcePath,
            CancellationToken cancel,
            Action onImageResolved = null)
        {
            return await PopulateFriendGameImageFileCacheAsync(
                    providerKey,
                    providerGameKey,
                    sourcePath,
                    FriendImageCachePathBuilder.GameIconFileName,
                    cancel,
                    onImageResolved)
                .ConfigureAwait(false);
        }

        public async Task<FriendGameImageCacheResult> PopulateFriendGameImageCacheAsync(
            string providerKey,
            string providerGameKey,
            string iconSourcePath,
            string coverSourcePath,
            CancellationToken cancel,
            Action onImageResolved = null)
        {
            var requests = new List<AchievementIconRequest>();
            var iconRequest = AddStableImageRequest(
                requests,
                iconSourcePath,
                FriendImageCachePathBuilder.BuildGameImageRelativePath(
                    providerKey,
                    providerGameKey,
                    FriendImageCachePathBuilder.GameIconFileName));
            var coverRequest = AddStableImageRequest(
                requests,
                coverSourcePath,
                FriendImageCachePathBuilder.BuildGameImageRelativePath(
                    providerKey,
                    providerGameKey,
                    FriendImageCachePathBuilder.GameCoverFileName));

            var resolvedPaths = await ResolveIconRequestsAsync(
                    requests,
                    forceRefreshExistingTargets: false,
                    cancel: cancel,
                    onGroupCompleted: onImageResolved)
                .ConfigureAwait(false);

            return new FriendGameImageCacheResult
            {
                IconPath = TryGetResolvedPath(iconRequest, resolvedPaths),
                CoverPath = TryGetResolvedPath(coverRequest, resolvedPaths)
            };
        }

        // Caches a friend game's icon and cover from the ownership source URLs. For Steam games with
        // an app id, a missing cover falls back to the library hero image, and anything still missing
        // falls back to the Steam store appdetails images.
        public async Task<FriendGameImageCacheResult> PopulateFriendGameImageCacheWithSteamFallbackAsync(
            string providerKey,
            string gameKey,
            FriendGameOwnership source,
            CancellationToken cancel,
            Action onImageResolved)
        {
            var result = await PopulateFriendGameImageCacheAsync(
                    providerKey,
                    gameKey,
                    source?.IconUrl,
                    source?.CoverUrl,
                    cancel,
                    onImageResolved)
                .ConfigureAwait(false);

            if (!(source?.AppId > 0) ||
                !string.Equals(providerKey, "Steam", StringComparison.OrdinalIgnoreCase))
            {
                return result;
            }

            var missingIcon = string.IsNullOrWhiteSpace(result?.IconPath);
            var missingCover = string.IsNullOrWhiteSpace(result?.CoverPath);
            if (!missingIcon && !missingCover)
            {
                return result;
            }

            if (!missingIcon && missingCover)
            {
                var heroResult = await TryPopulateSteamFriendGameImageFallbackAsync(
                        providerKey,
                        gameKey,
                        iconUrl: null,
                        coverUrl: SteamImageUrls.LibraryHero(source.AppId),
                        sourceIconUrl: source.IconUrl,
                        sourceCoverUrl: source.CoverUrl,
                        cancel: cancel)
                    .ConfigureAwait(false);
                result = MergeFriendGameImageResults(result, heroResult);
                missingCover = string.IsNullOrWhiteSpace(result?.CoverPath);
            }

            missingIcon = string.IsNullOrWhiteSpace(result?.IconPath);
            if (!missingIcon && !missingCover)
            {
                return result;
            }

            var storeFallback = await SteamImageUrls
                .GetStoreFallbackAsync(source.AppId, cancel, _logger)
                .ConfigureAwait(false);
            if (storeFallback == null)
            {
                return result;
            }

            var storeResult = await TryPopulateSteamFriendGameImageFallbackAsync(
                    providerKey,
                    gameKey,
                    iconUrl: missingIcon ? storeFallback.IconUrl : null,
                    coverUrl: missingCover ? storeFallback.CoverUrl : null,
                    sourceIconUrl: source.IconUrl,
                    sourceCoverUrl: source.CoverUrl,
                    cancel: cancel)
                .ConfigureAwait(false);
            return MergeFriendGameImageResults(result, storeResult);
        }

        private async Task<FriendGameImageCacheResult> TryPopulateSteamFriendGameImageFallbackAsync(
            string providerKey,
            string gameKey,
            string iconUrl,
            string coverUrl,
            string sourceIconUrl,
            string sourceCoverUrl,
            CancellationToken cancel)
        {
            var fallbackIconUrl = IsDistinctCacheableImageSource(iconUrl, sourceIconUrl) ? iconUrl : null;
            var fallbackCoverUrl = IsDistinctCacheableImageSource(coverUrl, sourceCoverUrl) ? coverUrl : null;
            if (string.IsNullOrWhiteSpace(fallbackIconUrl) && string.IsNullOrWhiteSpace(fallbackCoverUrl))
            {
                return null;
            }

            return await PopulateFriendGameImageCacheAsync(
                    providerKey,
                    gameKey,
                    fallbackIconUrl,
                    fallbackCoverUrl,
                    cancel,
                    onImageResolved: null)
                .ConfigureAwait(false);
        }

        private static bool IsDistinctCacheableImageSource(string candidate, string original)
        {
            return DiskImageService.IsCacheableImageSource(candidate) &&
                   !string.Equals(candidate?.Trim(), original?.Trim(), StringComparison.OrdinalIgnoreCase);
        }

        private static FriendGameImageCacheResult MergeFriendGameImageResults(
            FriendGameImageCacheResult primary,
            FriendGameImageCacheResult fallback)
        {
            if (fallback == null)
            {
                return primary;
            }

            if (primary == null)
            {
                return fallback;
            }

            return new FriendGameImageCacheResult
            {
                IconPath = StringCoalesce.FirstNonBlank(primary.IconPath, fallback.IconPath),
                CoverPath = StringCoalesce.FirstNonBlank(primary.CoverPath, fallback.CoverPath)
            };
        }

        // Removes a single friend game's cached images (achievement icons + game icon/cover) at
        // icon_cache/friendgames/{provider}/{gameKey}. Called when a provider-only friend game is
        // promoted to a Playnite-backed owned game and its provider-only icons become orphaned.
        public void DeleteFriendGameIconCache(string providerKey, string providerGameKey)
        {
            if (string.IsNullOrWhiteSpace(providerKey) || string.IsNullOrWhiteSpace(providerGameKey))
            {
                return;
            }

            var relativeFolder = FriendImageCachePathBuilder.BuildGameFolderRelativePath(
                providerKey,
                providerGameKey);
            _diskImageService.DeleteCacheRelativeDirectory(relativeFolder);
        }

        // Removes a game's retired compressed 128px icon folder. Called after a refresh has
        // repopulated and persisted original-resolution icon paths for the game.
        public void DeleteLegacyCompressedIconFolder(string gameId)
        {
            _diskImageService.DeleteLegacyCompressedGameIconFolder(gameId);
        }

        public Task<int> LinkIdenticalIconFilesAsync(string gameId, CancellationToken cancel)
        {
            return _diskImageService.LinkIdenticalGameIconFilesAsync(gameId, cancel);
        }

        private async Task<string> ResolveCacheRelativeImagePathAsync(
            string sourcePath,
            string relativeTargetPath,
            CancellationToken cancel,
            bool forceRefreshExistingTarget = false)
        {
            var targetPath = _diskImageService.ResolveCacheRelativePath(relativeTargetPath);
            return await ResolvePrimaryPathAsync(
                    sourcePath,
                    targetPath,
                    forceRefreshExistingTarget,
                    cancel)
                .ConfigureAwait(false);
        }

        private async Task PrepareSourcePathsAsync(
            IReadOnlyList<AchievementDetail> achievements,
            IReadOnlyDictionary<string, string> fileStems,
            string gameId,
            bool useSeparateLockedIcons,
            IReadOnlyDictionary<string, string> unlockedOverrides,
            IReadOnlyDictionary<string, string> lockedOverrides,
            bool overwriteExistingTargets,
            ISet<string> forceOverrideApiNames,
            CancellationToken cancel)
        {
            if (achievements == null || achievements.Count == 0)
            {
                return;
            }

            var hasOverrides = AchievementIconOverrideHelper.HasOverrides(unlockedOverrides, lockedOverrides);

            for (var i = 0; i < achievements.Count; i++)
            {
                cancel.ThrowIfCancellationRequested();

                var achievement = achievements[i];
                var apiName = NormalizeText(achievement?.ApiName);
                if (achievement == null)
                {
                    continue;
                }

                var fileStem = default(string);
                if (!string.IsNullOrWhiteSpace(apiName))
                {
                    fileStems.TryGetValue(apiName, out fileStem);
                }

                var forceThisAchievement = !string.IsNullOrWhiteSpace(apiName) &&
                    forceOverrideApiNames?.Contains(apiName) == true;
                var overwriteExistingTarget = overwriteExistingTargets || forceThisAchievement;

                var resolvedUnlockedOverride = default(string);
                var resolvedLockedOverride = default(string);

                if (hasOverrides && !string.IsNullOrWhiteSpace(fileStem))
                {
                    var unlockedSource = AchievementIconOverrideHelper.GetOverrideValue(unlockedOverrides, apiName);
                    if (!string.IsNullOrWhiteSpace(unlockedSource))
                    {
                        resolvedUnlockedOverride = await _managedCustomIconService
                            .MaterializeCustomIconAsync(
                                unlockedSource,
                                gameId,
                                fileStem,
                                AchievementIconVariant.Unlocked,
                                cancel,
                                overwriteExistingTarget: overwriteExistingTarget)
                            .ConfigureAwait(false);
                        if (!string.IsNullOrWhiteSpace(resolvedUnlockedOverride))
                        {
                            achievement.UnlockedIconPath = resolvedUnlockedOverride;
                        }
                    }

                    var lockedSource = AchievementIconOverrideHelper.GetOverrideValue(lockedOverrides, apiName);
                    if (!string.IsNullOrWhiteSpace(lockedSource))
                    {
                        resolvedLockedOverride = await _managedCustomIconService
                            .MaterializeCustomIconAsync(
                                lockedSource,
                                gameId,
                                fileStem,
                                AchievementIconVariant.Locked,
                                cancel,
                                overwriteExistingTarget: overwriteExistingTarget)
                            .ConfigureAwait(false);
                        if (!string.IsNullOrWhiteSpace(resolvedLockedOverride))
                        {
                            achievement.LockedIconPath = resolvedLockedOverride;
                        }
                    }
                }

                // A force-listed achievement whose override was cleared still points at the managed
                // custom file; restore the variant to the still-cached provider default so the stale
                // custom path is not persisted.
                if (forceThisAchievement && !string.IsNullOrWhiteSpace(fileStem))
                {
                    if (string.IsNullOrWhiteSpace(
                        AchievementIconOverrideHelper.GetOverrideValue(unlockedOverrides, apiName)))
                    {
                        achievement.UnlockedIconPath = RestoreDefaultIconPath(
                            achievement.UnlockedIconPath,
                            gameId,
                            apiName,
                            fileStem,
                            AchievementIconVariant.Unlocked);
                    }

                    if (string.IsNullOrWhiteSpace(
                        AchievementIconOverrideHelper.GetOverrideValue(lockedOverrides, apiName)))
                    {
                        achievement.LockedIconPath = RestoreDefaultIconPath(
                            achievement.LockedIconPath,
                            gameId,
                            apiName,
                            fileStem,
                            AchievementIconVariant.Locked);
                    }
                }

                var unlockedCandidate = ResolveUnlockedSourcePath(achievement);
                achievement.UnlockedIconPath = unlockedCandidate;
                var lockedCandidate = !string.IsNullOrWhiteSpace(resolvedLockedOverride)
                    ? resolvedLockedOverride
                    : achievement.LockedIconPath;
                achievement.LockedIconPath = AchievementIconOverrideHelper.ResolveEffectiveLockedPath(
                    unlockedCandidate,
                    lockedCandidate,
                    useSeparateLockedIcons,
                    !string.IsNullOrWhiteSpace(resolvedLockedOverride));
            }
        }

        // Restores a cleared override variant to the still-cached default: a borrowed metadata
        // icon first, then original resolution, then the retired compressed cache (the same order
        // the Icons tab preview uses). Paths that do not point at this game's managed custom icons
        // or a missing file are returned unchanged.
        private string RestoreDefaultIconPath(
            string currentPath,
            string gameId,
            string apiName,
            string fileStem,
            AchievementIconVariant variant)
        {
            var needsRestore = string.IsNullOrWhiteSpace(currentPath) ||
                _managedCustomIconService.IsManagedCustomIconPath(currentPath, gameId) ||
                IsMissingLocalFile(currentPath);
            if (!needsRestore)
            {
                return currentPath;
            }

            if (variant == AchievementIconVariant.Unlocked && Guid.TryParse(gameId, out var playniteGameId))
            {
                var borrowed = BorrowedIconPathAccessor?.Invoke(playniteGameId, apiName);
                if (!string.IsNullOrWhiteSpace(borrowed))
                {
                    return borrowed;
                }
            }

            var restored = _diskImageService.FindExistingAchievementIconCachePath(gameId, fileStem, variant);
            if (!string.IsNullOrWhiteSpace(restored))
            {
                return restored;
            }

            var legacy = _diskImageService.GetLegacyCompressedAchievementIconCachePath(gameId, fileStem, variant);
            return !string.IsNullOrWhiteSpace(legacy) && File.Exists(legacy)
                ? legacy
                : null;
        }

        private static bool IsMissingLocalFile(string path)
        {
            try
            {
                return Path.IsPathRooted(path) && !File.Exists(path);
            }
            catch (ArgumentException)
            {
                return false;
            }
        }

        // Shared achievement-icon pipeline for both owned and friend/provider-only games: build the
        // download requests, download/resolve them, and write the resolved paths back. Callers vary
        // only the output location (resolveTargetPath), whether a separate locked icon is produced,
        // and the unlocked/locked apply policy.
        private async Task PopulateAchievementIconsCoreAsync(
            IReadOnlyList<AchievementDetail> achievements,
            IReadOnlyDictionary<string, string> fileStems,
            string gameId,
            bool buildLockedRequests,
            bool forceRefreshExistingTargets,
            bool forceSquareIcons,
            bool reportInitialProgress,
            Func<AchievementDetail, string, AchievementIconVariant, string> resolveTargetPath,
            Func<AchievementDetail, string> resolveUnlockedFallback,
            Func<AchievementDetail, string, string, string> resolveLockedPath,
            CancellationToken cancel,
            Action<int, int> onIconProgress)
        {
            var iconRequests = BuildRequests(
                achievements,
                fileStems,
                gameId,
                buildLockedRequests,
                forceSquareIcons,
                resolveTargetPath);
            var resolvedPaths = await ResolveIconRequestsAsync(
                    iconRequests,
                    forceRefreshExistingTargets,
                    cancel,
                    onIconProgress,
                    reportInitialProgress)
                .ConfigureAwait(false);

            ApplyResolvedPaths(
                achievements,
                iconRequests,
                resolvedPaths,
                resolveUnlockedFallback,
                resolveLockedPath);
        }

        // Builds the icon-download requests for a set of achievements. The caller supplies the
        // target-path factory (owned games key by Playnite GUID; friends key by provider/game key)
        // and whether a distinct locked-variant request should be produced (friends never do).
        private List<AchievementIconRequest> BuildRequests(
            IReadOnlyList<AchievementDetail> achievements,
            IReadOnlyDictionary<string, string> fileStems,
            string gameId,
            bool buildLockedRequests,
            bool forceSquareIcons,
            Func<AchievementDetail, string, AchievementIconVariant, string> resolveTargetPath)
        {
            var requests = new List<AchievementIconRequest>();
            if (achievements == null || achievements.Count == 0 || resolveTargetPath == null)
            {
                return requests;
            }

            for (var i = 0; i < achievements.Count; i++)
            {
                var achievement = achievements[i];
                if (achievement == null || string.IsNullOrWhiteSpace(achievement.ApiName))
                {
                    continue;
                }

                if (!fileStems.TryGetValue(achievement.ApiName.Trim(), out var fileStem) ||
                    string.IsNullOrWhiteSpace(fileStem))
                {
                    continue;
                }

                AddRequest(
                    requests,
                    achievement,
                    ResolveUnlockedSourcePath(achievement),
                    gameId,
                    fileStem,
                    AchievementIconVariant.Unlocked,
                    forceSquareIcons,
                    resolveTargetPath);

                if (buildLockedRequests)
                {
                    AddRequest(
                        requests,
                        achievement,
                        ResolveDistinctLockedSourcePath(achievement),
                        gameId,
                        fileStem,
                        AchievementIconVariant.Locked,
                        forceSquareIcons,
                        resolveTargetPath);
                }
            }

            return requests;
        }

        private AchievementIconRequest AddStableImageRequest(
            ICollection<AchievementIconRequest> requests,
            string sourcePath,
            string relativeTargetPath)
        {
            if (requests == null ||
                string.IsNullOrWhiteSpace(relativeTargetPath) ||
                !IsSupportedSourcePath(sourcePath))
            {
                return null;
            }

            var request = new AchievementIconRequest
            {
                SourcePath = sourcePath,
                TargetPath = _diskImageService.ResolveCacheRelativePath(relativeTargetPath)
            };
            requests.Add(request);
            return request;
        }

        private async Task<string> PopulateFriendGameImageFileCacheAsync(
            string providerKey,
            string providerGameKey,
            string sourcePath,
            string fileName,
            CancellationToken cancel,
            Action onImageResolved)
        {
            var requests = new List<AchievementIconRequest>();
            var request = AddStableImageRequest(
                requests,
                sourcePath,
                FriendImageCachePathBuilder.BuildGameImageRelativePath(providerKey, providerGameKey, fileName));
            var resolvedPaths = await ResolveIconRequestsAsync(
                    requests,
                    forceRefreshExistingTargets: false,
                    cancel: cancel,
                    onGroupCompleted: onImageResolved)
                .ConfigureAwait(false);

            return TryGetResolvedPath(request, resolvedPaths);
        }

        private async Task<Dictionary<AchievementIconRequest, string>> ResolveIconRequestsAsync(
            IReadOnlyList<AchievementIconRequest> iconRequests,
            bool forceRefreshExistingTargets,
            CancellationToken cancel,
            Action<int, int> onIconProgress = null,
            bool reportInitialProgress = false,
            Action onGroupCompleted = null)
        {
            var resolvedPaths = new Dictionary<AchievementIconRequest, string>();
            if (iconRequests == null || iconRequests.Count == 0)
            {
                return resolvedPaths;
            }

            var groupedRequests = iconRequests
                .Where(request => request != null)
                .GroupBy(request => request.SourcePath, StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (groupedRequests.Count == 0)
            {
                return resolvedPaths;
            }

            // Only groups that actually need a download (target missing, or a forced refresh) count toward
            // icon-download progress. Groups whose target already exists on disk are resolved silently, so
            // already-cached icons never emit "downloading" progress. onGroupCompleted still fires once per
            // group because its callers track their own separate totals.
            var groupWork = groupedRequests
                .Select(group =>
                {
                    var requests = group.ToList();
                    var needsDownload = forceRefreshExistingTargets ||
                                        string.IsNullOrWhiteSpace(GetFirstExistingTargetPath(requests));
                    return (Requests: requests, NeedsDownload: needsDownload);
                })
                .ToList();

            var downloadTotal = groupWork.Count(work => work.NeedsDownload);
            var iconProgress = new IconDownloadProgress(downloadTotal);
            if (reportInitialProgress && downloadTotal > 0)
            {
                onIconProgress?.Invoke(0, downloadTotal);
            }

            var resolutionTasks = groupWork.Select(async work =>
            {
                var resolved = await ResolveGroupAsync(
                    work.Requests,
                    forceRefreshExistingTargets,
                    cancel).ConfigureAwait(false);

                lock (resolvedPaths)
                {
                    foreach (var pair in resolved)
                    {
                        resolvedPaths[pair.Key] = pair.Value;
                    }
                }

                if (cancel.IsCancellationRequested)
                {
                    return;
                }

                if (work.NeedsDownload && iconProgress.HasWork)
                {
                    var (downloaded, total) = iconProgress.AdvanceAndGetSnapshot();
                    onIconProgress?.Invoke(downloaded, total);
                }

                onGroupCompleted?.Invoke();
            }).ToArray();

            await Task.WhenAll(resolutionTasks).ConfigureAwait(false);
            return resolvedPaths;
        }

        private async Task<Dictionary<AchievementIconRequest, string>> ResolveGroupAsync(
            List<AchievementIconRequest> requests,
            bool forceRefreshExistingTargets,
            CancellationToken cancel)
        {
            var resolved = new Dictionary<AchievementIconRequest, string>();
            if (requests == null || requests.Count == 0)
            {
                return resolved;
            }

            var primaryPath = forceRefreshExistingTargets
                ? null
                : GetFirstExistingTargetPath(requests);

            if (string.IsNullOrWhiteSpace(primaryPath))
            {
                var primaryRequest = requests[0];
                primaryPath = await ResolvePrimaryPathAsync(
                    primaryRequest.SourcePath,
                    primaryRequest.TargetPath,
                    forceRefreshExistingTargets,
                    cancel).ConfigureAwait(false);
            }

            if (string.IsNullOrWhiteSpace(primaryPath) || !File.Exists(primaryPath))
            {
                return resolved;
            }

            // Normalize the primary to a capped centered square before locked variants copy it. Runs
            // for both freshly downloaded and already-cached primaries (rewrites only when
            // non-square or oversized), so the crop is independent of first-time download. Requests
            // in a group share a source and therefore the same ForceSquare value.
            var forceSquare = requests[0]?.ForceSquare == true;
            if (forceSquare)
            {
                await _diskImageService
                    .EnsureIconSquareAsync(primaryPath, MaxSquareIconDimension, cancel)
                    .ConfigureAwait(false);
            }

            for (var i = 0; i < requests.Count; i++)
            {
                var request = requests[i];
                var finalPath = ResolveEffectiveTargetPath(request);

                if (!string.Equals(primaryPath, finalPath, StringComparison.OrdinalIgnoreCase) &&
                    (!File.Exists(finalPath) || forceRefreshExistingTargets))
                {
                    finalPath = await _diskImageService
                        .CopyCachedIconAsync(primaryPath, finalPath, cancel, overwriteExistingTarget: forceRefreshExistingTargets)
                        .ConfigureAwait(false);
                }

                if (string.IsNullOrWhiteSpace(finalPath) || !File.Exists(finalPath))
                {
                    continue;
                }

                // A variant copied before the cap applied is still the full-size image.
                if (forceSquare && !string.Equals(primaryPath, finalPath, StringComparison.OrdinalIgnoreCase))
                {
                    await _diskImageService
                        .EnsureIconSquareAsync(finalPath, MaxSquareIconDimension, cancel)
                        .ConfigureAwait(false);
                }

                resolved[request] = finalPath;
            }

            return resolved;
        }

        // Icons are always cached at original resolution and format (decode size 0 disables the
        // retired downscale/re-encode path in DiskImageService).
        private static string ResolveEffectiveTargetPath(AchievementIconRequest request)
        {
            return request == null
                ? null
                : DiskImageService.ResolveTargetPathForSource(request.TargetPath, request.SourcePath, decodeSize: 0);
        }

        private async Task<string> ResolvePrimaryPathAsync(
            string sourcePath,
            string targetPath,
            bool forceRefreshExistingTargets,
            CancellationToken cancel)
        {
            if (!IsSupportedSourcePath(sourcePath) || string.IsNullOrWhiteSpace(targetPath))
            {
                return null;
            }

            try
            {
                if (IsHttpIconPath(sourcePath))
                {
                    return await _diskImageService
                        .GetOrDownloadIconToPathAsync(
                            sourcePath,
                            targetPath,
                            decodeSize: 0,
                            cancel: cancel,
                            overwriteExistingTarget: forceRefreshExistingTargets)
                        .ConfigureAwait(false);
                }

                return await _diskImageService
                    .GetOrCopyLocalIconToPathAsync(
                        sourcePath,
                        targetPath,
                        decodeSize: 0,
                        cancel: cancel,
                        overwriteExistingTarget: forceRefreshExistingTargets)
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancel.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger?.Debug(ex, string.Format(
                    "Failed to resolve achievement icon path for {0}.",
                    sourcePath));
                return null;
            }
        }

        // Writes resolved icon paths back onto the achievements. The unlocked fallback (used when
        // no request resolved) and the locked-path policy differ between owned games (custom-icon
        // overrides + separate-locked setting) and friends (locked mirrors unlocked).
        private void ApplyResolvedPaths(
            IReadOnlyList<AchievementDetail> achievements,
            IReadOnlyList<AchievementIconRequest> requests,
            IReadOnlyDictionary<AchievementIconRequest, string> resolvedPaths,
            Func<AchievementDetail, string> resolveUnlockedFallback,
            Func<AchievementDetail, string, string, string> resolveLockedPath)
        {
            var requestsByAchievement = (requests ?? Array.Empty<AchievementIconRequest>())
                .Where(request => request?.Achievement != null)
                .GroupBy(request => request.Achievement)
                .ToDictionary(
                    group => group.Key,
                    group => group.ToList());

            foreach (var achievement in achievements ?? Array.Empty<AchievementDetail>())
            {
                if (achievement == null)
                {
                    continue;
                }

                requestsByAchievement.TryGetValue(achievement, out var achievementRequests);

                var unlockedResolved = GetResolvedPathForVariant(
                    achievementRequests,
                    AchievementIconVariant.Unlocked,
                    resolvedPaths);
                var finalUnlockedPath = !string.IsNullOrWhiteSpace(unlockedResolved)
                    ? unlockedResolved
                    : resolveUnlockedFallback(achievement);
                achievement.UnlockedIconPath = finalUnlockedPath;

                var resolvedLockedCandidate = GetResolvedPathForVariant(
                    achievementRequests,
                    AchievementIconVariant.Locked,
                    resolvedPaths);
                achievement.LockedIconPath = resolveLockedPath(
                    achievement,
                    finalUnlockedPath,
                    resolvedLockedCandidate);
            }
        }

        // Owned locked-path policy: honor a distinct managed custom locked icon and the
        // separate-locked-icons setting, otherwise fall back to the unlocked icon.
        private string ResolveOwnedLockedPath(
            AchievementDetail achievement,
            string finalUnlockedPath,
            string resolvedLockedCandidate,
            string gameId,
            bool useSeparateLockedIcons)
        {
            var finalLockedCandidate = resolvedLockedCandidate ?? achievement.LockedIconPath;

            // A download that did not resolve leaves the remote URL in place. The cache stores local
            // paths only, so treat it as absent rather than persisting a path that can never render.
            if (IsHttpIconPath(finalLockedCandidate))
            {
                finalLockedCandidate = null;
            }

            var hasExplicitLockedIcon = _managedCustomIconService.IsManagedCustomIconPath(
                    finalLockedCandidate,
                    gameId) &&
                HasDistinctLockedSource(finalUnlockedPath, finalLockedCandidate);
            return AchievementIconOverrideHelper.ResolveEffectiveLockedPath(
                finalUnlockedPath,
                finalLockedCandidate,
                useSeparateLockedIcons,
                hasExplicitLockedIcon);
        }

        private void AddRequest(
            ICollection<AchievementIconRequest> requests,
            AchievementDetail achievement,
            string sourcePath,
            string gameId,
            string fileStem,
            AchievementIconVariant variant,
            bool forceSquare,
            Func<AchievementDetail, string, AchievementIconVariant, string> resolveTargetPath)
        {
            if (requests == null ||
                achievement == null ||
                resolveTargetPath == null ||
                string.IsNullOrWhiteSpace(sourcePath) ||
                string.IsNullOrWhiteSpace(fileStem))
            {
                return;
            }

            // Owned games skip sources that are already managed custom icons; friend sources are
            // provider URLs, for which this check is a harmless no-op (gameId is null there).
            if (_managedCustomIconService.IsManagedCustomIconPath(sourcePath, gameId))
            {
                return;
            }

            // A borrowed icon already stored in the game's metadata source folder is used from
            // there; copying it to the game's own folder would store every borrowed icon twice.
            if (AchievementIconCachePathBuilder.IsMetadataSourceIconPath(sourcePath, gameId))
            {
                return;
            }

            var targetPath = resolveTargetPath(achievement, fileStem, variant);
            if (string.IsNullOrWhiteSpace(targetPath))
            {
                return;
            }

            requests.Add(new AchievementIconRequest
            {
                Achievement = achievement,
                Variant = variant,
                SourcePath = sourcePath,
                TargetPath = targetPath,
                ForceSquare = forceSquare
            });
        }

        private static string TryGetResolvedPath(
            AchievementIconRequest request,
            IReadOnlyDictionary<AchievementIconRequest, string> resolvedPaths)
        {
            if (request == null || resolvedPaths == null)
            {
                return null;
            }

            return resolvedPaths.TryGetValue(request, out var resolvedPath)
                ? resolvedPath
                : ResolveExistingTargetPath(request);
        }

        private static string ResolveExistingTargetPath(AchievementIconRequest request)
        {
            if (request == null)
            {
                return null;
            }

            var effectiveTargetPath = ResolveEffectiveTargetPath(request);
            if (!string.IsNullOrWhiteSpace(effectiveTargetPath) && File.Exists(effectiveTargetPath))
            {
                return effectiveTargetPath;
            }

            return File.Exists(request.TargetPath) ? request.TargetPath : null;
        }

        private static string GetResolvedPathForVariant(
            IReadOnlyList<AchievementIconRequest> requests,
            AchievementIconVariant variant,
            IReadOnlyDictionary<AchievementIconRequest, string> resolvedPaths)
        {
            if (requests == null || requests.Count == 0)
            {
                return null;
            }

            for (var i = 0; i < requests.Count; i++)
            {
                var request = requests[i];
                if (request?.Variant != variant)
                {
                    continue;
                }

                var resolvedPath = TryGetResolvedPath(request, resolvedPaths);
                if (!string.IsNullOrWhiteSpace(resolvedPath))
                {
                    return resolvedPath;
                }
            }

            return null;
        }

        private static string GetFirstExistingTargetPath(IReadOnlyList<AchievementIconRequest> requests)
        {
            if (requests == null || requests.Count == 0)
            {
                return null;
            }

            for (var i = 0; i < requests.Count; i++)
            {
                var targetPath = ResolveEffectiveTargetPath(requests[i]);
                if (!string.IsNullOrWhiteSpace(targetPath) && File.Exists(targetPath))
                {
                    return targetPath;
                }
            }

            return null;
        }

        private static string ResolveGameId(GameAchievementData data)
        {
            if (data?.PlayniteGameId != null && data.PlayniteGameId.Value != Guid.Empty)
            {
                return data.PlayniteGameId.Value.ToString("D");
            }

            return Guid.Empty.ToString("D");
        }

        private static string ResolveUnlockedSourcePath(AchievementDetail achievement)
        {
            if (achievement == null)
            {
                return null;
            }

            if (IsSupportedSourcePath(achievement.UnlockedIconPath))
            {
                return achievement.UnlockedIconPath;
            }

            return IsSupportedSourcePath(achievement.LockedIconPath)
                ? achievement.LockedIconPath
                : null;
        }

        private static string ResolveDistinctLockedSourcePath(
            AchievementDetail achievement)
        {
            if (achievement == null ||
                !HasDistinctLockedSource(achievement.UnlockedIconPath, achievement.LockedIconPath) ||
                !IsSupportedSourcePath(achievement.LockedIconPath))
            {
                return null;
            }

            return achievement.LockedIconPath;
        }

        private static bool HasDistinctLockedSource(string unlockedIconPath, string lockedIconPath)
        {
            if (string.IsNullOrWhiteSpace(lockedIconPath))
            {
                return false;
            }

            if (string.IsNullOrWhiteSpace(unlockedIconPath))
            {
                return true;
            }

            return !string.Equals(
                unlockedIconPath.Trim(),
                lockedIconPath.Trim(),
                StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsSupportedSourcePath(string iconPath)
        {
            return DiskImageService.IsCacheableImageSource(iconPath);
        }

        private static string NormalizeText(string value)
        {
            var normalized = (value ?? string.Empty).Trim();
            return string.IsNullOrWhiteSpace(normalized) ? null : normalized;
        }

        internal static bool IsHttpIconPath(string iconPath)
        {
            return !string.IsNullOrWhiteSpace(iconPath) &&
                   (iconPath.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                    iconPath.StartsWith("https://", StringComparison.OrdinalIgnoreCase));
        }

    }
}
