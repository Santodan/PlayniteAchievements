using System;
using System.Collections.Generic;
using System.Linq;
using Playnite.SDK.Models;
using PlayniteAchievements.Models.Achievements;

namespace PlayniteAchievements.Providers.Local
{
    // Local data of removed games (#93). Every entry point swallows its own failures: none of this
    // may stop a library change or a refresh.
    public partial class LocalSavesProvider
    {
        private static LocalRemovedGameArchive RemovedGames()
        {
            var path = PlayniteAchievementsPlugin.Instance?.GetPluginUserDataPath();
            return string.IsNullOrWhiteSpace(path) ? null : new LocalRemovedGameArchive(path);
        }

        private static IEnumerable<string> PlatformKeys(Game game) => game.PlatformIds?.Select(id => id.ToString()) ?? Enumerable.Empty<string>();

        /// <summary>Call before the removed game's cache is deleted.</summary>
        internal static void ArchiveRemovedGame(Game game, Func<GameAchievementData> cached)
        {
            try
            {
                var settings = ProviderRegistry.Settings<LocalSettings>();
                var archive = RemovedGames();
                if (game == null || settings == null || archive == null) return;
                var data = cached?.Invoke();
                var entry = new LocalRemovedGame
                {
                    GameId = game.Id, Name = game.Name, InstallDirectory = game.InstallDirectory,
                    Platforms = PlatformKeys(game).ToList(), RemovedUtc = DateTime.UtcNow,
                    Overrides = LocalRemovedGameArchive.TakeOverrides(settings, game.Id)
                };
                if (data?.ProviderKey == "Local")
                {
                    foreach (var row in data.Achievements?.Where(a => a?.Unlocked == true && !string.IsNullOrWhiteSpace(a.ApiName)) ?? Enumerable.Empty<AchievementDetail>())
                        entry.Unlocks[row.ApiName] = row.UnlockTimeUtc;
                }
                archive.Add(entry);
                if (entry.Overrides.Count > 0) PersistRemovedGameChange(settings);
            }
            catch (Exception ex) { PlayniteAchievementsPlugin.Instance?.LogRemovedGameFailure(ex, game?.Name); }
        }

        /// <summary>Gives a re-added game its Local overrides back.</summary>
        internal static void RestoreRemovedGame(Game game)
        {
            try
            {
                var settings = ProviderRegistry.Settings<LocalSettings>();
                var archive = RemovedGames();
                if (game == null || settings == null || archive == null) return;
                var entry = archive.Claim(game.Id, game.Name, game.InstallDirectory, PlatformKeys(game));
                if (entry == null || entry.Overrides.Count == 0) return;
                if (LocalRemovedGameArchive.RestoreOverrides(settings, game.Id, entry.Overrides)) PersistRemovedGameChange(settings);
                entry.Overrides.Clear();
                archive.Complete(entry);
            }
            catch (Exception ex) { PlayniteAchievementsPlugin.Instance?.LogRemovedGameFailure(ex, game?.Name); }
        }

        /// <summary>
        /// Unlocks a re-added game's achievements again, once. Cached-unlock protection keeps them
        /// from then on, so this follows that setting.
        /// </summary>
        private static void ApplyRemovedGameUnlocks(Game game, GameAchievementData data)
        {
            try
            {
                if (data?.Achievements == null || data.Achievements.Count == 0 ||
                    PlayniteAchievementsPlugin.Instance?.Settings?.Persisted?.PreserveCachedUnlocksOnRefresh == false) return;
                var archive = RemovedGames();
                var entry = archive?.Claim(game.Id, game.Name, game.InstallDirectory, PlatformKeys(game));
                if (entry == null || entry.Unlocks.Count == 0) return;
                var matched = 0;
                foreach (var row in data.Achievements)
                {
                    if (row?.ApiName == null || !entry.Unlocks.TryGetValue(row.ApiName, out var time)) continue;
                    matched++;
                    if (row.Unlocked) continue;
                    row.Unlocked = true;
                    row.UnlockTimeUtc = time;
                }
                // Nothing in common means another list was read; keep waiting for the right one.
                if (matched == 0) return;
                entry.Unlocks.Clear();
                archive.Complete(entry);
            }
            catch (Exception ex) { PlayniteAchievementsPlugin.Instance?.LogRemovedGameFailure(ex, game?.Name); }
        }

        /// <summary>Archives settings left behind by games that are no longer in the library.</summary>
        internal static void ArchiveOrphanedOverrides(ICollection<Guid> libraryIds)
        {
            try
            {
                var settings = ProviderRegistry.Settings<LocalSettings>();
                var archive = RemovedGames();
                // An empty library means it is not loaded, not that every game is gone.
                if (settings == null || archive == null || libraryIds == null || libraryIds.Count == 0) return;
                var orphans = LocalRemovedGameArchive.OverriddenGameIds(settings).Where(id => !libraryIds.Contains(id)).ToList();
                foreach (var id in orphans)
                    archive.Add(new LocalRemovedGame { GameId = id, RemovedUtc = DateTime.UtcNow, Overrides = LocalRemovedGameArchive.TakeOverrides(settings, id) });
                if (orphans.Count > 0) PersistRemovedGameChange(settings);
            }
            catch (Exception ex) { PlayniteAchievementsPlugin.Instance?.LogRemovedGameFailure(ex, "orphaned overrides"); }
        }

        private static void PersistRemovedGameChange(LocalSettings settings)
        {
            ProviderRegistry.Write(settings);
            PlayniteAchievementsPlugin.Instance?.PersistSettingsForUi();
        }
    }
}
