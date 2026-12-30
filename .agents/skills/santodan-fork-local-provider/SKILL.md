---
name: santodan-fork-local-provider
description: Map of the Santodan-Fork Local achievement provider - save discovery, schemas/metadata, offline cache, native emulator/port sources, per-game Local Overrides, Local Saves context menus, imports, and custom Local polling. Use before changing or debugging Local detection, identity, metadata, overrides or polling, to go straight to the right files.
---

# Local provider map

Read `santodan-fork-context` rules first. Paths are relative to the repository root.
`LocalSavesProvider.cs` is 11k lines: search by symbol or literal filename, and don't
read the whole file.

## Core files

- Provider: `source/Providers/Local/LocalSavesProvider.cs`, plus fork partials in
  `source/Providers/Local/Santodan/`:
  `LocalSavesProvider.SantodanDiscovery.cs`, `.SantodanOfflineCache.cs`
  (`LocalOfflineSchemaCache.cs`), `.SantodanPolling.cs`, `.SantodanStartupBaseline.cs`,
  `.NativeSources.cs`, `.AwnCompat.cs` (Achievement Watcher Next formats, extra roots,
  GreenLuma registry, portable saves from emulator configs), `.StatLinks.cs` + `AwnStatLinkInference.cs`
  (Stats.ini counters, see below), `.AwnPlatforms.cs` (GOG/Ubisoft product-id saves mapped to a Steam schema, SocialClub
  name-keyed folders, FF7 2013, Ubisoft objective-id remap).
- AWN compatibility record: `source/Providers/Local/Santodan/AWN_SYNC.md` (last compared AWN
  commit, AWN-to-fork map, deferred items). Update it whenever AWN behavior is ported.
- Recognized save files: grep the literals `"achievements.json"`, `"achievements.ini"`,
  `"user_stats.ini"`, `"achievement_progress.json"`, `"tenoke.ini"`, `"SOVEREIGN.ini"`,
  `"LumaPlay.ini"`, `"achievements_db.json"` (Nemirtingas Epic). The full list is
  `LocalAchievementIniFileNames` (adds `achiev.ini`, `Achievements.Bin`, `achieve.dat`,
  `CreamAPI.Achievements.cfg`, `stats.ini`, `stats.bin`, `achievement`); every INI-like file is
  parsed by `ParseLocalSaveFileWithAwnFormats`, and `IsAwnSaveFileAccepted` guards generic names.
- Stats.ini counters (#97): CODEX/RUNE `[UserStats]` and OnlineFix `[Stats]` (OnlineFix keeps
  `<appid>\Stats\Stats.ini` and leaves `Achievements.ini` empty). `FindAwnStatsFiles` (beside
  achievements.ini, the folder, its `Stats` subfolder) -> `ApplyAwnStatProgressAsync` (value >= goal
  unlocks; also runs with no achievements.ini). Links from `ResolveAwnStatLinksAsync`: appcache/GBE
  (`GetAwnStatLinks`) -> saved `local_schema_cache\stat_links\<appid>.json` -> Nemirtingas
  games-infos-datas `stats_thresholds` -> `AwnStatLinkInference.Infer` over keyless
  GetGameAchievements goals (`_<api name>` suffix, or numbered series `stat_N` -> `ACHIEVEMENT_N`;
  never guesses between two). Polling fingerprints these Stats.ini files. Test: `AwnStatLinkInferenceTests`.
- Settings model: `source/Providers/Local/LocalSettings.cs` (also holds all fork notification
  and Memories settings), `Santodan/LocalSettings.NativeSources.cs`.
- Settings UI: `source/Providers/Local/LocalSettingsView.xaml` (+ `.xaml.cs`). Sections:
  General/icon, folders and missing-file interval, refresh on close, multiple-folder
  warning, SteamHunters categories, Steam path/user, metadata priority, automatic
  folders and path variables, custom/excluded folders, Offline Cache, Import,
  SuccessStory.
- Native consoles/ports: `source/Providers/Local/Santodan/NativeSources/`
  (`NativeSourceReader.cs`, `NativeTrophyReader.cs`, `NativeLocation*.cs`,
  `NativeX360PortTable.cs` + `NativeX360Ports.json` (Xbox 360 recomp port table, re:Blue bonus),
  `NativeXllnReader.cs` (Games for Windows - LIVE / XLiveLessNess, SPA definitions; the
  xlive-steamworks bridge via `xlive_steamworks.json`), `NativeSourceReader.AwnPorts.cs` (AWN 3.13:
  sources `protoachievements`, `meritline`, `evac`, `cogbox`, `recomplauncher`; XEXRecomp
  `hdd\achievements.bin`, GOW3rehooked, Lantern, Uncharted own dumps, PS3 sets beside the JSON;
  collection games picked by `CollectionGame` or the Playnite name; `NativeSourceResult.Port` marks the layout),
  `NativeSourcesSettingsView.cs`, `NativePortDefinitions.json`, icons and licenses).
  The user doc is `NATIVE_SOURCES_GUIDE.md`. Keep the license/attribution files.
- Xbox 360 definition downloads (`GetNativeXboxDefinitionsAsync`, dbox.tools; 30 s, two tries) return
  the failure reason, which is appended to the `NATIVE SOURCE:` log message. Inspect never downloads (#93).
- `NativeSourceReader.AwnRecompPorts.cs` (AWN 3.13.3, #93; test `NativeSourceAwnRecompPortsTests`):
  - Text ports `savagewind`, `supernova1`, `supernova2`, `nebula` (`ParseTextPort`): a file without its final
    newline or header is still being written and throws, so cached unlocks stay. `ReadMerged` merges several saves.
  - PS3 text ports (God of War Collection PC, Killzone 2 K2XPC), source `ps3recomp`: `NPWR*.txt` under `userdata`,
    or RACiT `trophies.txt`; definitions come from the disc copy, a folder or decrypted `.iso` (`NativeIsoReader`,
    `NativeSourceResult.SchemaEntry`). Several games in one port: `CollectionGame` (NPWR set) or the Playnite name.
  - The Order: 1886, source `ps4recomp`: sealed `unlocks.txt` (`ParseSealed`, FNV-1a 64); a wrong seal is refused.
  - GTA VI runtimes, source `meritline`: `IsGta6Runtime` (shader-replace files); `ReadMeritline` merges every
    recorder from `MeritlineSaves(root)`, not only the newest.
- `NativeTrophyReader` reads `TROPHY.TRP` with a 48-byte (version 1) or 64-byte header.
- SteamFix (FreeTP.Org): `FreeTP\UserData\Achievements.ini` in the install, found by
  `EnumerateAwnInstallConfigSaveFolders`; a section with only `time=` counts as unlocked.
- Disabled native sources: `NativeSourceReader.Detect(root, disabled)` never picks a disabled
  `recomplauncher`, and Inspect reads nothing from a disabled source (#93).
- PS3 Recomp saves (`NativeSourceReader.Ps3Saves`): the `installer/launch.txt` folder (`cwd=`,
  `env=PS3_GAMEDATA_ROOT=`), `gamedata/trophies`, `user/trophies`, then any `trophies` folder up to
  three levels down; `Ps3MatchingSet` keeps the TROPHY.TRP's NPWR set when several exist. Unlock
  time is `timestamp` (Unix) or `tick` (microseconds since 0001, `Ps3Tick`). `Detect` also accepts
  `installer/launch.txt` and an existing NPWR json (after the PS4 check, never with `sce_sys`) (#93).
- Project Dream (`projectdream`, Sonic Dream Team): detected from `ProjectDream.exe`; save
  `<install>/PCSaveData/achievements.txt`, one unlocked id per line, no dates; ids match exactly or by
  the part after the last dot. Definitions: bundled `projectdream` entry in `NativePortDefinitions.json`
  (46, from the game's English strings; Exophase Apple icons via `PortIconBase` and a `globalPercent` rarity snapshot, read by `JsonSchema` into `NativeAchievement.Percent`); `<install>/achievements-schema.json` or a per-game JSON
  definition file replaces it (#93).
- Native Exophase icons/rarity (#93), no upstream edit: `NativeSources/NativeSourceMetadata.cs` maps a source
  to an Exophase console (`ExophasePlatform`: ps3/ps4/ps5/xbox-360, else null) and `ReadNativeSourceAsync`
  sets `MetadataHints.PlatformSlug`, which upstream's own-platform Exophase source reads first. The static
  ctor in `LocalSavesProvider.NativeMetadata.cs` adds "Local" to `MetadataChoices.ExophaseRarityProviders`
  and `ExophaseIconProviders` (after the settings migration, which seeds per platform from that set).
  Non-native Local games carry no slug, so Exophase records no match for them.
- Offline refresh (#93): **Local Saves > Refresh from local files (offline)** (`RefreshLocalGameOffline` in
  `PlayniteAchievementsPlugin.LocalMenus.cs`) starts a Local-only refresh with `PreferCachedDefinitions`
  (metadata keeps stored values) inside `LocalOfflineRefreshScope` (AsyncLocal), which makes
  `CanUseLocalSchemaNetworkAsync` return false. Any new network path in Local must go through that check.
- Native deep search (#93): `NativeSources/NativeDeepScan.cs`. In `NativeSourceReader.Resolve`, when no
  standard unlock/definition file exists, the install folder is walked (10 levels, 6000 dirs, 4 s) with
  `NativeLocationFiles.SavePatterns`/`DefinitionPatterns`; x360 tomls must be `<8hex>.toml`/`achievements.toml`.
  Hits persist in `<plugin data>/native_deep_scan.json` (re-walked when the file is gone; misses retried after
  10 min). Never with an explicit file or configured save/definition folders, nor for kyty/xlln/markerpatch/
  madnesspatch. Inspect (source Automatic) calls `NativeDeepScan.Detect`; `Detect` only reads `CachedSource`.
- Multiple-folder notification (`NotifyAmbiguousFolderSelection`) opens Manage on the `LocalOverrides` tab.
- Import: `LocalFolderGamesImporter.cs`, `LocalImportTargetDialog.xaml`,
  `LocalSuccessStoryImportService.cs`.

## Where the UI lives

- Global: Santodan-Fork > Platforms > Local. Only Local, its native entries and the
  Steam secondary view are added to `ForkProviderNavigationItems` in
  `source/Views/SettingsControl.xaml.cs` (`BuildProviderNavigationItems`; grep
  `ForkProviderNavigationItems.Add`).
- Per game: Manage Achievements > **Local Overrides** tab
  (`source/Views/ManageAchievements/ManageAchievementsOverridesTab.xaml`). Sub-tabs:
  Local Saves & Schema (`source/Views/GameOptionsLocalOverridesSection.xaml`: cached
  unlock protection, save folder override, refresh on close; its picker lists each candidate
  folder plus its save files via `GetLocalSaveFileChoices`, `HasLocalSourceChoices`), Native Sources
  (`GameOptionsNativeSourcesSection.xaml`), Steam (App ID, Steam user, account),
  Epic (Nemirtingas), LumaPlay, RetroAchievements. View model:
  `source/ViewModels/ManageAchievementsViewModel.ForkOverrides.cs`.
- Custom schema: Manage Achievements > Custom Schema (`ManageAchievementsCustomSchemaTab.xaml`).
- Context menu: `source/PlayniteAchievementsPlugin.Menus.cs`, section
  `PluginLocalGameMenuSection` = "Playnite Achievements|Local Saves" (Download expected
  achievements.json, Set forced Steam App ID, Change Steam User, Set local save folder,
  Change Provider). Actions are in `PlayniteAchievementsPlugin.LocalMenus.cs`. Refresh
  exclusion is under the "Maintenance" submenu.

## Polling (Performance tab options)

`source/Services/InGameMonitoring/SantodanLocalPolling.cs`, `SantodanPollingScope.cs`,
`SantodanPollingConfiguration.cs`, `SantodanStartupBaselineStore.cs`,
`LocalPollingDirectoryCache.cs`, `LocalPollingFingerprintGate.cs`;
`source/Services/Refresh/RefreshRuntime.SantodanPolling.cs`. The scope must not leak
into concurrent or upstream work, and an unknown fingerprint falls back to a full refresh.
Options and defaults: `source/Views/Settings/General/ForkPerformanceSettingsSection.xaml`,
`source/Services/Settings/ForkPerformanceDefaults.cs`, `docs/ForkPerformanceOptions.md`
(git-ignored; may be missing).

## Rules that are easy to break

- Removed games (#93): `LocalRemovedGameArchive.cs` and `LocalSavesProvider.RemovedGames.cs` keep every
  Guid-keyed `LocalSettings` dictionary and the Local unlocks in `local_removed_games.json`. Archived from
  `Games_ItemCollectionChanged` before the cache cleanup (orphans at startup), restored by name plus
  platform or install folder. Unlock restore follows cached-unlock protection. Test: `LocalIssue93Tests`.
- Separate save-source identity from Steam schema identity. An explicit App ID override
  beats links/notes for schema selection.
- Without an App ID, refresh still resolves install and name-keyed save folders (null
  `appId` to `TryResolveLocalFolder`); `TryGetResolvedFolderInfo` (the per-game picker)
  must do the same, or the picker and its Refresh stay empty.
- LumaPlay: `TryGetConfiguredLumaPlayAppId` (forced Uplay App ID, then `LumaPlay.ini`
  `UplayGameID`) keys the `HKCU\SOFTWARE\LumaPlay` registry unlocks only. It must not set
  `isSchemaAppIdForced`; the Steam schema comes from `UplaySteamTable`, then the name
  search. Polling adds `BuildLumaPlayRegistryFingerprint`, since no file changes on unlock.
- Custom schema rows read `points`/`score`/`gamerscore` and percent from
  `globalPercent`/`percent`/`rarity` (numbers, `"12.5%"`, `"12,5"`); no percent means Common.
- Public SteamHunters definitions need no authentication and must never import another
  user's unlocks.
- Cached unlock protection: failed or empty payloads stay protected; disabled protection
  accepts valid lower counts.
- Successful refreshes must report written game IDs (normal and custom-poll paths).
- Local saves (`SqlNadoCacheStore.SaveCurrentUserGameData`) keep earned rows unlocked, then
  `SqlNadoCacheBehavior.SyncUnlockedCountFromRows` rewrites `UserGameProgress.AchievementsUnlocked`
  from the rows. It once stored 0 for every Local game (id bound as the scalar default);
  `SqlNadoSchemaManager.RepairLocalUnlockedCountsOnce` fixes old data. Test: `LocalUnlockedCountTests`.
- The Steam appcache schema `.bin` holds every language: its parsers
  (`ParseLocalizedTokenValue`, `ResolveSteamKvLocalizedField`) take `GetSteamLanguage()`
  first, then `english`. Never hardcode English there: an appcache-only schema (SteamHunters
  down) is cached in memory and offline under the user's language.
- Steam Community achievements pages: fetch only through `GetSteamCommunityAchievementsHtmlAsync`
  (`/achievements/{appId}?l=<lang>` plus the `Steam_Language` cookie). The old
  `/stats/{appId}/achievements?l=` URL redirects and drops the language, and its English text is
  merged over the localized schema with `preferSourceText` (#96).
- Local schema Steam token (`SteamApiTokenService.GetSessionTokenAsync`, wired in
  `SteamDataProvider`): the store async-config token is tried first; on failure (Steam now answers
  403) it falls back to upstream's client-token session via `SteamWebApiTokenResolver.ResolveBrowserAsync`.

User doc to keep in sync: `LOCAL_PROVIDER_TROUBLESHOOTING.md` (its Performance section
mirrors the Performance tab). Checklist sections: `## Local provider and game overrides`,
`## Native emulator...`, `## Experimental Performance tab`.
