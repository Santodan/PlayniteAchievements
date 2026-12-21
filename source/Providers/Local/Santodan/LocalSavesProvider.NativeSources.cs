using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Playnite.SDK.Models;
using PlayniteAchievements.Common;
using PlayniteAchievements.Models.Achievements;

namespace PlayniteAchievements.Providers.Local
{
    public partial class LocalSavesProvider
    {
        private bool TryGetNativeConfiguration(Game game, out NativeSourceConfiguration config, out string install)
        {
            config = null;
            install = null;
            if (game == null) return false;
            var settings = ProviderRegistry.Settings<LocalSettings>();
            if (settings?.NativeSourcesEnabled == false) return false;
            EnsureNativeDeepScanCache();
            settings?.NativeSourceOverrides?.TryGetValue(game.Id, out config);
            install = ResolveNativeInstall(game, config, settings);
            var source = config?.Source;
            if (source == "disabled") return false;
            if (string.IsNullOrWhiteSpace(source) || source == "auto") source = NativeSourceReader.Detect(string.IsNullOrWhiteSpace(config?.InstallPath) ? install : ExpandNativePath(game, config.InstallPath), settings?.DisabledNativeSources);
            if (string.IsNullOrWhiteSpace(source) || settings?.DisabledNativeSources?.Contains(source) == true) return false;
            config = new NativeSourceConfiguration
            {
                Source = source,
                InstallPath = ExpandNativePath(game, config?.InstallPath),
                SavePath = ExpandNativePath(game, config?.SavePath),
                SchemaPath = ExpandNativePath(game, config?.SchemaPath),
                Profile = config?.Profile ?? "", CollectionGame = config?.CollectionGame ?? "", UserId = config?.UserId ?? ""
            };
            return true;
        }

        internal string InspectNativeSource(Game game, NativeSourceConfiguration draft)
        {
            if (game == null) return "No game selected.";
            var config = new NativeSourceConfiguration
            {
                Source = draft?.Source ?? "auto", Profile = draft?.Profile ?? "", CollectionGame = draft?.CollectionGame ?? "", UserId = draft?.UserId ?? "",
                InstallPath = ExpandNativePath(game, draft?.InstallPath),
                SavePath = ExpandNativePath(game, draft?.SavePath),
                SchemaPath = ExpandNativePath(game, draft?.SchemaPath)
            };
            var settings = ProviderRegistry.Settings<LocalSettings>();
            EnsureNativeDeepScanCache();
            var install = ResolveNativeInstall(game, config, settings);
            var root = string.IsNullOrWhiteSpace(config.InstallPath) ? install : config.InstallPath;
            var source = config.Source == "auto" ? NativeSourceReader.Detect(root, settings?.DisabledNativeSources) : config.Source;
            var deepDetected = false;
            if (string.IsNullOrWhiteSpace(source) && config.Source == "auto")
            {
                // Inspect is the user's explicit request, so a port with its own layout may be walked
                // here; the hit is remembered and automatic detection uses it from then on.
                source = NativeDeepScan.Detect(root);
                deepDetected = source != null;
            }
            // A disabled source reads nothing, so its files are not listed as if they were in use.
            if (!string.IsNullOrWhiteSpace(source) && settings?.DisabledNativeSources?.Contains(source) == true)
                return (NativeSourceCatalog.Find(source)?.Name ?? source) + " is disabled in Santodan-Fork → Platforms, so nothing is read from it.";
            var context = CreateNativeReadContext(game, source, settings);
            var result = NativeSourceReader.Read(install, config, null, context: context);
            var enabled = settings?.NativeSourcesEnabled != false;
            return (enabled ? "" : "This source is disabled in Santodan-Fork → Platforms.\n") +
                (deepDetected ? "Source detected by a deep search of the install folder.\n" : "") + result.Description +
                "\nConfigured save folders: " + (string.IsNullOrWhiteSpace(context.Locations.SaveFolders) ? "Automatic" : context.Locations.SaveFolders) +
                "\nConfigured definition folders: " + (string.IsNullOrWhiteSpace(context.Locations.DefinitionFolders) ? "Game install / bundled definitions" : context.Locations.DefinitionFolders) +
                "\nConfigured emulator folders: " + (string.IsNullOrWhiteSpace(context.Locations.EmulatorFolders) ? "None" : context.Locations.EmulatorFolders) +
                "\nProfile preference: " + (!string.IsNullOrWhiteSpace(config.Profile) ? config.Profile : string.IsNullOrWhiteSpace(context.Locations.Profile) ? "Automatic; exact choice required if ambiguous" : context.Locations.Profile) +
                (source == "kytyps5" ? "\nKyty user preference: " + (!string.IsNullOrWhiteSpace(config.UserId) ? config.UserId : string.IsNullOrWhiteSpace(context.Locations.UserId) ? "Follow Kyty.ini" : context.Locations.UserId) : "");
        }

        private async Task<GameAchievementData> ReadNativeSourceAsync(Game game, NativeSourceConfiguration config, string install)
        {
            var dataRoot = PlayniteAchievementsPlugin.Instance?.GetPluginUserDataPath();
            var cache = string.IsNullOrWhiteSpace(dataRoot) ? null : Path.Combine(dataRoot, "icon_cache", game.Id.ToString(), "original", "native", config.Source);
            var context = CreateNativeReadContext(game, config.Source, ProviderRegistry.Settings<LocalSettings>());
            var result = await Task.Run(() => NativeSourceReader.Read(install, config, cache, context: context)).ConfigureAwait(false);
            // Xbox 360 games of a collection launcher take the same dbox.tools list by their title.
            var xbox = config.Source == "x360recomp" || config.Source == "cogbox" || result.Port == "evac-xbox360";
            if (!result.Success && xbox && string.IsNullOrWhiteSpace(config.SchemaPath) &&
                string.IsNullOrWhiteSpace(context.Locations.DefinitionFolders) && string.IsNullOrWhiteSpace(result.Schema))
            {
                // A port-table match knows its title even when the list is not named after it (ACH-DATA).
                var download = await GetNativeXboxDefinitionsAsync(result.TitleId ?? result.Save, dataRoot).ConfigureAwait(false);
                if (download.Path != null)
                {
                    config.SchemaPath = download.Path;
                    result = await Task.Run(() => NativeSourceReader.Read(install, config, cache, context: context)).ConfigureAwait(false);
                }
                else if (download.Failure != null)
                {
                    result.Message += Environment.NewLine + "Xbox 360 definitions were not downloaded: " + download.Failure;
                }
            }
            Log("NATIVE SOURCE: game='" + game.Name + "' " + result.Description);
            if (!result.Success) return null;
            var data = new GameAchievementData
            {
                ProviderKey = ProviderKey, ProviderGameKey = NativeSourceIdentity.Key(config.Source, result.Save, result.Schema, config.CollectionGame),
                PlayniteGameId = game.Id, GameName = game.Name, LastUpdatedUtc = DateTime.UtcNow,
                // Lets upstream's Exophase source find the console page for icons and rarity.
                MetadataHints = NativeSourceMetadata.Hints(result.Port == "evac-ps4" ? "ps4recomp" : result.Port == "evac-xbox360" ? "x360recomp" : config.Source),
                Achievements = result.Achievements.Select((a, i) => new AchievementDetail
                {
                    ApiName = "native:" + config.Source + ":" + a.Id, DisplayName = a.Name, Description = a.Description,
                    Unlocked = a.Unlocked, UnlockTimeUtc = a.Time, Hidden = a.Hidden,
                    UnlockedIconPath = a.Icon, LockedIconPath = a.Icon, HasSourceUnlockedIcon = !string.IsNullOrWhiteSpace(a.Icon),
                    DisplayOrder = i, Points = a.Points, ProgressNum = a.Progress, ProgressDenom = a.Goal, GlobalPercentUnlocked = a.Percent,
                    Rarity = a.Percent.HasValue ? PercentRarityHelper.GetRarityTier(a.Percent.Value) : RarityTier.Common,
                    TrophyType = a.TrophyType, IsCapstone = a.TrophyType == "platinum"
                }).ToList()
            };
            return data;
        }

        private async Task<(string Path, string Failure)> GetNativeXboxDefinitionsAsync(string save, string dataRoot)
        {
            if (string.IsNullOrWhiteSpace(save) || string.IsNullOrWhiteSpace(dataRoot)) return (null, "the title ID is unknown (no unlock file was found).");
            var title = Path.GetFileNameWithoutExtension(save);
            if (!Regex.IsMatch(title, "^[0-9a-fA-F]{8}$")) title = Path.GetFileName(Path.GetDirectoryName(save));
            if (!Regex.IsMatch(title ?? "", "^[0-9a-fA-F]{8}$")) return (null, "no title ID could be read from the unlock file's path.");
            title = title.ToUpperInvariant();
            var target = Path.Combine(dataRoot, "local_schema_cache", "native-xbox", title + ".json");
            if (File.Exists(target))
            {
                try { if (NativeSourceReader.JsonSchema(JToken.Parse(NativeSourceReader.Text(target)), Path.GetDirectoryName(target)).Count > 0) return (target, null); }
                catch (Exception ex) { Log("NATIVE XBOX SCHEMA CACHE: " + ex.Message); }
            }
            if (ProviderRegistry.Settings<LocalSettings>()?.DownloadNativeXboxDefinitions == false)
                return (null, "there is no cached list for " + title + " and downloading is turned off.");
            if (!await CanUseLocalSchemaNetworkAsync().ConfigureAwait(false))
                return (null, "there is no cached list for " + title + " and the network is unavailable or this is an offline refresh.");

            var failure = "";
            // dbox.tools can take well over the usual few seconds, so allow a slow answer and one retry.
            for (var attempt = 1; attempt <= 2; attempt++)
            {
                try
                {
                    using (var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30), MaxResponseContentBufferSize = NativeSourceReader.MaxTextBytes })
                    {
                        var response = JArray.Parse(await client.GetStringAsync("https://dbox.tools/api/achievements/v1/" + title).ConfigureAwait(false));
                        var rows = new JArray();
                        foreach (var entry in response.Take(2048))
                        {
                            if (!string.Equals((string)entry["title_id"], title, StringComparison.OrdinalIgnoreCase)) continue;
                            var translations = entry["localizations"] as JArray;
                            var text = translations?.FirstOrDefault(t => (string)t["locale"]?["locale"] == "en-US") ?? translations?.FirstOrDefault();
                            if (text == null || entry["achievement_id"] == null) continue;
                            rows.Add(new JObject { ["id"] = entry["achievement_id"], ["displayName"] = text["name"], ["description"] = text["description"], ["gamerscore"] = entry["gamerscore"], ["hidden"] = entry["is_secret"] });
                        }
                        if (NativeSourceReader.JsonSchema(rows, Path.GetDirectoryName(target)).Count == 0)
                            return (null, "dbox.tools has no achievements for " + title + ".");
                        Directory.CreateDirectory(Path.GetDirectoryName(target));
                        var temporary = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
                        try { File.WriteAllText(temporary, rows.ToString()); if (File.Exists(target)) File.Replace(temporary, target, null); else File.Move(temporary, target); }
                        finally { if (File.Exists(temporary)) File.Delete(temporary); }
                        return (target, null);
                    }
                }
                catch (Exception ex)
                {
                    failure = ex is OperationCanceledException ? "dbox.tools did not answer in time." : "dbox.tools request failed: " + ex.Message;
                    Log("NATIVE XBOX SCHEMA: title=" + title + " attempt=" + attempt + ": " + failure);
                }
            }
            return (null, failure + " Refresh again later.");
        }

        // Return unknown so both monitors refresh native sources. This also sees the first save
        // created after startup and avoids fingerprints that omit log rotation or moved schemas.
        private bool HasNativeSource(Game game) => TryGetNativeConfiguration(game, out _, out _);

        private string ExpandNativePath(Game game, string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return "";
            var expanded = ExpandFolderPaths(_api, game, path).Where(p => !string.IsNullOrWhiteSpace(p)).Take(2).ToArray();
            return expanded.Length == 1 ? expanded[0] : path;
        }

        private string ExpandNativeFolders(Game game, string paths) => string.Join(Environment.NewLine,
            NativeSourceLocations.Split(paths).SelectMany(p =>
            {
                var expanded = ExpandFolderPaths(_api, game, p).Where(v => !string.IsNullOrWhiteSpace(v)).ToArray();
                return expanded.Length == 0 ? new[] { p } : expanded;
            }));

        // Deep-search hits persist beside the plugin's other data (NativeDeepScan).
        private static void EnsureNativeDeepScanCache()
        {
            if (NativeDeepScan.CacheFile != null) return;
            var dataRoot = PlayniteAchievementsPlugin.Instance?.GetPluginUserDataPath();
            if (!string.IsNullOrWhiteSpace(dataRoot)) NativeDeepScan.CacheFile = Path.Combine(dataRoot, "native_deep_scan.json");
        }

        private NativeSourceReadContext CreateNativeReadContext(Game game, string source, LocalSettings settings)
        {
            EnsureNativeDeepScanCache();
            NativeSourceLocations saved = null;
            if (source != null) settings?.NativeSourceLocations?.TryGetValue(source, out saved);
            var locations = (saved ?? new NativeSourceLocations()).Copy();
            locations.InstallFolders = ExpandNativeFolders(game, locations.InstallFolders);
            locations.SaveFolders = ExpandNativeFolders(game, locations.SaveFolders);
            locations.DefinitionFolders = ExpandNativeFolders(game, locations.DefinitionFolders);
            locations.EmulatorFolders = ExpandNativeFolders(game, locations.EmulatorFolders);
            locations.SettingsFile = string.IsNullOrWhiteSpace(locations.SettingsFile) ? "" : ExpandNativeFolders(game, locations.SettingsFile);
            return new NativeSourceReadContext { GameName = game?.Name, GameId = game?.GameId, Locations = locations };
        }

        private string ResolveNativeInstall(Game game, NativeSourceConfiguration config, LocalSettings settings)
        {
            if (!string.IsNullOrWhiteSpace(config?.InstallPath)) return ExpandNativePath(game, config.InstallPath);
            var install = PathExpansion.ExpandGamePath(_api, game, game.InstallDirectory)?.Trim();
            var source = config?.Source ?? "auto";
            if (Directory.Exists(install) && (source != "auto" || NativeSourceReader.Detect(install) != null)) return install;
            try
            {
                var roots = NativeSourceLocations.Split(ExpandNativeFolders(game, settings?.NativeGameLibraryFolders)).ToList();
                foreach (var option in NativeSourceCatalog.Sources.Where(s => s.Key != "auto" && (source == "auto" || s.Key == source)))
                {
                    var context = CreateNativeReadContext(game, option.Key, settings);
                    roots.AddRange(NativeSourceLocations.Split(context.Locations.InstallFolders));
                    if (option.Key == "kytyps5") roots.AddRange(NativeLocationFiles.KytyGameFolders(context.Locations));
                }
                var found = NativeLocationDiscovery.FindInstall(null, game.Name, game.GameId, source, roots);
                if (found != null) return found;
                if (settings?.NativeUseQuiver != false)
                    return NativeQuiverDiscovery.FindInstall(game.Name, NativeSourceLocations.Split(ExpandNativeFolders(game, settings?.NativeQuiverFolders))) ?? install;
            }
            catch (Exception ex) when (ex is IOException || ex is InvalidDataException || ex is UnauthorizedAccessException || ex is Newtonsoft.Json.JsonException || ex is ArgumentException)
            { Log("NATIVE LOCATION DISCOVERY: " + ex.Message); }
            return install;
        }
    }
}
