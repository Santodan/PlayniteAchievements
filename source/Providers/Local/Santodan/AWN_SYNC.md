# Achievement Watcher Next (AWN) sync record

AWN (https://github.com/Shirowwww/Achievement-Watcher-Next) is the reference for Local save
compatibility. Compare against it on every upstream update (see the
`santodan-fork-upstream-update` skill), then update this file.

## Last compared

- AWN commit: `72ac84a2` (2026-12-30, development build v3.13.3-nightly.75)
- Compared on: 2026-12-30, outside an upstream update. Ported: the items listed below as `3.13.3`.
- Previous comparison: `c189f7028bf8ffc6ea9c6a37ae6bc957342d0bd1` (2026-12-13, 3.13.1) on 2026-12-14 (294 AWN
  commits since `f9903eb`, 3.12.8). Ported: the sources and fixes listed below as `3.13`; the rest of those commits is AWN's own interface, accounts,
  Linux, crack replacement, Game Health and write-side work.

## Coverage map (AWN source -> fork implementation)

| AWN | Fork |
| --- | --- |
| `app/parser/emuSaveRoots.js` `SAVE_ROOTS` | `LocalSavesProvider.GetLocalRootPaths` + `Santodan/LocalSavesProvider.AwnCompat.cs` `GetAwnCompatSaveRoots` (also used by `LocalFolderGamesImporter.GetImportRoots`) |
| `app/parser/steam.js` `SAVE_FOLDER_FILES` | `LocalSavesProvider.LocalAchievementIniFileNames`, `SupportedAchievementRelativeDirectories`; generic names guarded by `IsAwnSaveFileAccepted` |
| `app/parser/emuSave.js` (`decodeSaveEntries`, `normalizeSaveEntry`, RAZOR1911) | `AwnCompat.cs` `ParseLocalSaveFileWithAwnFormats`, `ApplyAwnIniShapes`, `ParseRazor1911Save` |
| `app/util/rldBlob.js` | `AwnCompat.cs` `TryDecodeRldBlob` |
| `app/parser/sse.js` + `achievementSchemaIndex.js` CRC lookup | `AwnCompat.cs` `ParseSmartSteamEmuStats`, `RemapAwnCrcEntries` (called from `CorrelateLocalEntriesWithSchema`) |
| `app/parser/greenluma.js` | `AwnCompat.cs` `TryGetGreenLumaRegistryEntries` (used when no save file exists) |
| `app/parser/userDir.js` (emulator configs), `goldberg.js` `readConfiguredSavePath` | `AwnCompat.cs` `EnumerateAwnInstallConfigSaveFolders` (hooked into `GetInstallLocalAchievementFolders`) |
| `app/parser/gog.js`, `gogUniverseLan.js`, `uplayR2.js`/`uplayR2Live.js` (save dirs, objective keys), `uplaySteamTable.js` + `assets/uplay-steam.json`, `socialclub*.js`, `ff7.js` + `assets/ff7-achievements.json`, `anadiusNative.js` (export dir) | `Santodan/LocalSavesProvider.AwnPlatforms.cs` (`ResolveAwnPlatformSteamAppIdAsync`, `RemapAwnObjectiveIdEntries`, `GetAwnNameKeyedSaveFolders`, FF7), `NativeSources/AwnUplaySteam.json` |
| `app/parser/steam.js` `mergeSiblingStats`, `statProgress.js` | `AwnCompat.cs` `GetAwnStatLinks`; `LocalSavesProvider.StatLinks.cs` `ApplyAwnStatProgressAsync`, `ResolveAwnStatLinksAsync` (appcache/GBE, saved cache, games-infos-datas `stats_thresholds`, keyless counter goals); `AwnStatLinkInference.cs` (`inferStatLinks` suffix rule plus a fork-only numbered-series rule, `stat_N` to `ACHIEVEMENT_N`, #97) |
| `app/parser/x360Ports.js`, `x360RecompFormats.js` (unleashed, ini-earned), `reblueBonus.js` | `NativeSources/NativeX360PortTable.cs` + `NativeX360Ports.json` (regenerate the JSON by parsing the `PORTS` literal as text, never by running it) |
| `app/parser/xlln.js`, `xllnSpa.js` | `NativeSources/NativeXllnReader.cs` (native source `xlln`) |
| 3.13: `app/parser/protoachievements.js` + `assets/protoachievements.json`, `meritline.js` + `assets/meritline.json` (English catalog) | `NativeSources/NativeSourceReader.AwnPorts.cs` (`ParseProtoAchievements`, `MeritlineSaves`, `ParseMeritline`), bundled in `NativePortDefinitions.json` (sources `protoachievements`, `meritline`) |
| 3.13: `x360RecompFormats.js` `parseXexRecompBin`, `x360RecompDiscovery.js` `xexRecompTarget`, `xex.js` `readTitleId`; `x360Ports.js` `reimagined` layout | `NativeSourceReader.AwnPorts.cs` (`ParseXexRecompBin`, `XexTitleId`, `XexRecompTitle`); `NativeX360PortTable.cs` (`reimagined`, runtime folder of a launcher home), `NativeX360Ports.json` regenerated |
| 3.13: `ps4Recomp.js` (GOW3rehooked, Uncharted own dumps and `(ucN)` headers #266), `ps4RecompProgress.js` id lists, `ps4RecompLantern.js`, `ps4RecompLogs.js` | `NativeSourceReader.AwnPorts.cs` (`IsRehooked`, `RehookedFiles`, `IsLantern`, `LanternDirs`, `UnchartedOwnDump`); `NativeSourceReader.ReadPs4` / `CollectionContext` |
| 3.13: `ps4RecompEvac.js`, `x360RecompCollections.js` (EVAC, COGBox) | `NativeSourceReader.AwnPorts.cs` (`EvacGames`, `ParseEvacUnlocks`, `SfoTitleId`, `CogboxEntries`, `CogboxCatalog`; sources `evac`, `cogbox`; game picked by the collection game or the Playnite name) |
| 3.13: `recompAchievements.js`, `util/recompLauncher.js` | `NativeSourceReader.AwnPorts.cs` (`RecompLauncherGame`, `RecompLauncherSchema`, `RecompLauncherUnlocks`; source `recomplauncher`, detected last) |
| 3.13: `xlln.js` xlive-steamworks bridge | `NativeXllnReader.cs` (`FindBridge`, `BridgeExecutable`, `BridgeStateFiles`, `ParseBridgeState`) |
| 3.13: `ps3Recomp.js` `gamedataSets` (#263, #280) | `NativeSourceReader.AwnPorts.cs` `Ps3SetDefinitions`; `Ps3Saves` reads `game/gamedata/trophies` |
| 3.13: `watchdog/util/achievementIndex.js` save spelling twins (#226) | `LocalSavesProvider.ApplyIniField`: a differently spelled twin never relocks an unlocked entry |
| 3.13.3: `recompPortTable.js`, `recompPortFormats.js` (savagewind, supernova1, supernova2, nebula) | `NativeSources/NativeSourceReader.AwnRecompPorts.cs` (`ParseTextPort`, `IsNebula`, `NebulaSave`), definitions in `NativePortDefinitions.json` |
| 3.13.3: `ps3Recomp.js`, `ps3RecompLauncher.js` text saves (God of War Collection PC #297, Killzone 2 K2XPC #307), installed sets with `trophies.txt` (RACiT) | `NativeSourceReader.AwnRecompPorts.cs` (`IsPs3TextPort`, `ParsePs3Text`, `Ps3Discs`, `ResolvePs3Text`, `Ps3InstalledSets`, `NativeIsoReader`) |
| 3.13.3: `ps4RecompProgress.js` `parseSealed`, `ps4RecompConfig.js` `profileDir` (The Order: 1886) | `NativeSourceReader.AwnRecompPorts.cs` (`IsSealedPs4`, `ResolveSealedPs4`, `ParseSealed`) |
| 3.13.3: `meritline.js`, `gta6Runners.js` (other GTA VI runtimes and recorders) | `NativeSourceReader.AwnRecompPorts.cs` (`IsGta6Runtime`, `Gta6RecordFiles`, `ReadMeritline`, `Gta6Rows`), `NativeSourceReader.AwnPorts.cs` (`MeritlineSaves`) |
| 3.13.3: SteamFix (FreeTP.Org, #293) | `AwnCompat.cs` `EnumerateAwnInstallConfigSaveFolders` (`FreeTP\UserData`) |
| `app/parser/recompPortTable.js`, `recompPortFormats.js`, `app/assets/recomp-ports.json` | `NativeSources/NativeSourceReader.cs`, `NativeSourceConfiguration.cs`, `NativeLocationFiles.cs`, `NativePortDefinitions.json` (entries copied unchanged; notice in `THIRD-PARTY.txt`) |

Ported sources keyed by another id: GOG (Nemirtingas Galaxy, UniverseLAN), Ubisoft (Goldberg Uplay
R1/R2), Rockstar (Goldberg SocialClub), FINAL FANTASY VII 2013, the anadius export, Games for Windows -
LIVE (XLiveLessNess, native source `xlln`), plus the Xbox 360 recomp port table and re:Blue bonus.

Ported formats: Goldberg/GSE/EMPRESS JSON (lenient: string/number flags, list layout, BOM),
CODEX/RUNE/CPY INI with progress, OnlineFix, TENOKE (inline and `[STATS]` progress), SOVEREIGN,
RLD! (`State`/`Time` hex values, time-only builds), ALI213 `HaveAchieved`, Hoodlum
`[AchievementsUnlockTimes]`, 3DM `[State]`/`[Time]`, SKIDROW `ACHIEVE_DATA`, CreamAPI cfg with 7-digit
times, SmartSteamEmu `stats.bin`, RAZOR1911 `achievement`, GreenLuma registry, SteamFix (`time` only).

Ported recomp ports: dusklight, ghostship, sms, smseclipse, smb1r, dkrr, smas, rr64, gdiffuser,
nectar, nectar2, fh2azimuth, sanctuary, issn, issnfl, deadnation, savagewind, supernova1,
supernova2, nebula.

## Deferred (not ported yet)

- 3.13 items read elsewhere or not applicable: the RPCS3, Xenia and shadPS4 fixes (upstream's own providers),
  RUNE achievement-list seeding and index order (written into saves), PS5 ports and the Xbox console imports,
  EA/Ubisoft/PlayStation account sources, and the Watchdog late-unlock window (#273): the fork's in-game
  notifier already accepts any unlock dated after the session started.
- 3.13.3: Epic emulator (Nemirtingas) counters in `stats.json`; anadius unlocks saved without a name;
  RecompLauncher list pictures and medal grades from points; Xbox 360 games listed before their first unlock;
  GTA VI custom packs and PengVIn (Linux); Switch emulator sources, TrophyNX and Greeny; companion program
  lists. The Xbox 360 port table itself is unchanged since `c189f70`.
- Meritline's other 13 catalog languages and Linux/Wine hosts; COGBox catalogue texts in other languages.

- AWN's write side (setting up or repairing emulators, the anadius XML-to-ini bridge, Uplay R2
  schema generation, relocking): the fork only reads saves.
- x360 port details that need the game data: region choice from `default.xex` when one exe plays
  several titles, launcher `--user_data_root` arguments, and Linux-only paths.
- Linux/Wine prefix hosts (`util/winHosts.js`): the fork is Windows-only.

PS3 Recomp (`ps3Recomp.js`): the `installer/launch.txt` `cwd=` / `env=PS3_GAMEDATA_ROOT=` trophies folder and launch.txt detection are ported (`NativeSourceReader.Ps3Saves`). Fork additions beyond AWN (#93): `user/trophies`, a nested `trophies` folder search, the NPWR-matched set when several exist, and the `tick` unlock time (microseconds since 0001). `NativeTrophyReader` also reads version 1 `TROPHY.TRP` packages (48-byte header), which AWN does not.
