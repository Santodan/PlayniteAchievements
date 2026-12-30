# Fork maintenance bundle

## Achievement Watcher Next 3.13.3 ports and manual update check - 2026-12-30

Captures the Local ports from AWN `72ac84a2` (Savage Wind, SuperNova1/2, Nebula, God of War
Collection PC, Killzone 2 K2XPC, The Order: 1886, more GTA VI runtimes), SteamFix saves, version 1
`TROPHY.TRP` files (#93), `CheckForUpdatesNow()` for the StartPage Enhanced updates button,
and the `Check for update` button in Santodan-Fork > General.
Refreshed against the unchanged v4.3.4 baseline (`3aa335410848f621e50088e4c92acd2befd2d0e6`): 295
overlays (2 new), 3 localization recipes. Preflight and actual replay passed, and all 2900 compared
files matched the working tree. The Release rebuild succeeded; the full test run had 6483 passes and
three failures: DayCounts_FollowUnlockTimeOverrides_AndSkipAManuallyLinkedGames,
BundledToastTemplate_LoadsThroughTheRuntimeXamlParser and
HelperExe_CarriesAFullVersionResourceAndManifest. Live checks in Playnite are pending.

## Exophase verification for metadata lookups - 2026-12-23

Local games that use Exophase only for icons or rarity never reached the verification window (#93).
The client now remembers the challenged page, and `RefreshRuntime.ExophaseVerification.cs` offers
verification after the refresh. Refreshed against the unchanged v4.3.4 baseline
(`3aa335410848f621e50088e4c92acd2befd2d0e6`). The Release rebuild succeeded; preflight and actual
replay passed. No new test, and live verification in Playnite is pending, including whether passing the
check in the visible window unblocks the offscreen loads.

## Issue #93 follow-up - 2026-12-21

Each entry was refreshed against the unchanged v4.3.4 baseline (3aa335410848f621e50088e4c92acd2befd2d0e6) in its own commit. Preflight and actual replay passed for each. Live checks in Playnite are pending.

### Xbox 360 definition downloads

`GetNativeXboxDefinitionsAsync` returns the path or the failure reason, with a 30 s timeout and two attempts. The Release rebuild succeeded; the full test run had two failures (`DayCounts_...`, `HelperExe_...`).

### Removed games keep their Local data

`LocalRemovedGameArchive` and `LocalSavesProvider.RemovedGames.cs`, hooked from `Games_ItemCollectionChanged` and `OnApplicationStarted`. The Release rebuild succeeded; test failures were limited to DayCounts_FollowUnlockTimeOverrides_AndSkipAManuallyLinkedGames, HelperExe_CarriesAFullVersionResourceAndManifest.

### Exophase pause while blocked

`ExophaseBlockBreaker` in `ExophaseApiClient`. The pause also applies to manual refreshes, which then offer verification without loading the page first. The Release rebuild succeeded; test failures were limited to DayCounts_FollowUnlockTimeOverrides_AndSkipAManuallyLinkedGames, HelperExe_CarriesAFullVersionResourceAndManifest.

Later the same day, manual refreshes were changed to ignore the pause: they load the page first and offer
verification only if it is still challenged, and passing verification ends the pause. Preflight and replay
passed and the Release rebuild succeeded. Test failures: DayCounts_FollowUnlockTimeOverrides_AndSkipAManuallyLinkedGames,
BundledToastTemplate_LoadsThroughTheRuntimeXamlParser and HelperExe_CarriesAFullVersionResourceAndManifest.

### GameJolt revealed icons

`GameJoltRevealedIcons` and `AchievementIconService.DiscardCachedIcons`, called from `RefreshRuntime` before icons are cached. The Release rebuild succeeded; test failures were limited to DayCounts_FollowUnlockTimeOverrides_AndSkipAManuallyLinkedGames, HelperExe_CarriesAFullVersionResourceAndManifest.

### Disabled native sources

`NativeSourceReader.Detect` takes the disabled sources, and `InspectNativeSource` returns before reading. The Release rebuild succeeded; test failures were limited to DayCounts_FollowUnlockTimeOverrides_AndSkipAManuallyLinkedGames, HelperExe_CarriesAFullVersionResourceAndManifest.

## Exophase browser verification - 2026-12-21

When Exophase returns a Cloudflare challenge during a manual single-game refresh,
**Verify on Exophase** opens the achievement URL in Playnite's visible browser.
The user completes the site's verification, and the refresh reads the achievements
from that same browser. Background refreshes stay silent. A blocked or dismissed
request preserves cached achievements and is recorded as a failed refresh.

The bundle retains the v4.3.4 baseline (`3aa335410848f621e50088e4c92acd2befd2d0e6`).
Preflight and actual replay passed. The replayed Exophase changes and localization
matched the working source, and protected file hashes matched before and after
replay. The Release rebuild and 35 Exophase client tests passed for the implementation.
Danny confirmed live verification and refresh for GTA VI on Xbox Series in Playnite.

Editor **Choose List** also uses verification when it refreshes a manually linked
Exophase list. The Manual provider fetches definitions and applies its stored
unlock state. The updated bundle passed preflight and replay on the same baseline.
The Release rebuild succeeded and 299 Exophase/Manual tests passed, with the known
`DayCounts_FollowUnlockTimeOverrides_AndSkipAManuallyLinkedGames` failure in the
broader run. Live verification through **Choose List** has not been confirmed.

When replacing a game's existing list, the Manual refresh carries
`IgnoreProviderRoutingOverrides` from request planning through target selection.
This lets the selected list reach Exophase verification even when the game has a
saved provider override. The Release rebuild and 92 focused tests passed,
including the regression for an existing provider preference.

## Local unlocked count recount - 2026-12-09

Preserve the Local recount in `SqlNadoCacheStore.SaveCurrentUserGameData`: after earned rows are kept
unlocked, `SqlNadoCacheBehavior.SyncUnlockedCountFromRows` rewrites
`UserGameProgress.AchievementsUnlocked` from the unlocked `UserAchievements` rows. The old inline
call passed the id as a lone `long`, which SqlNado binds as `ExecuteScalar`'s default value, so every
Local save stored 0; the id now goes in `new object[] { ... }`. `SqlNadoSchemaManager` runs
`RepairLocalUnlockedCountsOnce` on both schema success paths, guarded by the `CacheMetadata` key
`santodan_local_unlocked_count_repair_v1` (not the upstream `SchemaVersion`), to recount existing
Local rows once. New test: `tests/.../SqlNado/LocalUnlockedCountTests.cs` (overlay).

Refreshed against the unchanged v4.3.4 baseline (`3aa335410848f621e50088e4c92acd2befd2d0e6`).
Release build passed; SqlNado tests 163 of 164 passed, the failure being the known upstream
`DayCounts_...` (fails without this change too). Clean three-way preflight and actual replay on a
fresh v4.3.4 clone passed (280 overlays, three localization recipes); all non-protected, non-XAML
paths matched the working tree (newline normalized), and the bundle skills match `.agents/skills`
and `~/.claude/skills`. Live checks pending: the repair log line on first start, and Local games'
stored counts after a refresh.

## Local offline refresh - 2026-12-02

Preserve **Local Saves > Refresh from local files (offline)** (#93). The menu entry is in the fork's
Local Saves section of `PlayniteAchievementsPlugin.Menus.cs` (hidden while a refresh runs); its
action `RefreshLocalGameOffline` in `PlayniteAchievementsPlugin.LocalMenus.cs` starts a Local-only
explicit refresh with `PreferCachedDefinitions` (the metadata overlay keeps stored values and asks no
source) inside `LocalOfflineRefreshScope`, an `AsyncLocal` flag that makes
`CanUseLocalSchemaNetworkAsync` return false for that refresh only. The scope reaches the refresh
because the menu action runs on the UI thread and `PluginWindowService` starts the refresh with
`Task.Run` inside it; recheck that if upstream changes how the progress window starts a refresh.
The label is `LOCPlayAch_Menu_LocalOfflineRefresh` (en_US only).

Tooling note: replay writes a new localization key in sorted key order, so a key inserted elsewhere
in the working dictionary leaves a one-file order difference after replay (same keys and values).
The working `en_US.xaml` was taken from the replay output to match.

Refreshed against the unchanged v4.3.4 baseline (`3aa335410848f621e50088e4c92acd2befd2d0e6`).
Release build passed; 6428 of 6431 tests passed, one skipped, and the same two upstream failures
(`DayCounts_...`, `BundledToastTemplate_...`); a new test covers the scope flowing only into work
started inside it. Clean three-way preflight and actual replay on a fresh v4.3.4 clone passed
(277 overlays, three localization recipes); all 2882 non-protected paths matched the working tree
(newline normalized), and the bundle skills match `.agents/skills` and `~/.claude/skills`. Live
checks pending: the menu entry offline (network disconnected) in desktop and fullscreen modes.

## Native console icons and rarity from Exophase - 2026-12-02

Preserve the fork-only route that gives console native sources Exophase icons and rarity (#93)
without editing upstream metadata code. `NativeSources/NativeSourceMetadata.cs` maps a source to
its Exophase console (`ExophasePlatform`: `ps3recomp` ps3; `ps4recomp`, `sanctuary`, `issn`,
`issnfl`, `deadnation` ps4; `kytyps5` ps5; `x360recomp`, `fh2azimuth` xbox-360; others null),
and `ReadNativeSourceAsync` sets it as `MetadataHints.PlatformSlug`, which upstream's own-platform
Exophase source reads before the servicing provider. The static constructor in
`LocalSavesProvider.NativeMetadata.cs` adds "Local" to `MetadataChoices.ExophaseRarityProviders`
and `ExophaseIconProviders` (runtime `ICollection<string>` add; warns if upstream makes them
read-only). It must run after `MetadataSettingsMigration.Seed`, which seeds per-platform rarity
from that set: the Local provider type initializes when the providers are created, after settings
load. Non-native Local games carry no slug, so Exophase records no match for them once. On each
upstream update, check that `ExophaseMetadataProvider.OwnPlatformSlug` still prefers the hint and
that `ResolveMetadataChoices`/`ResolvePlatformDefaults` still read those two sets.

Refreshed against the unchanged v4.3.4 baseline (`3aa335410848f621e50088e4c92acd2befd2d0e6`).
Release rebuild passed; 6427 of 6430 tests passed, one skipped, and the same two upstream
failures (`DayCounts_...`, `BundledToastTemplate_...`); two new tests cover the console mapping
and the resolved Local choices. Clean three-way preflight and actual replay on a fresh v4.3.4
clone passed (276 overlays, three localization recipes); all 2881 non-protected paths matched the
working tree (newline normalized), and the bundle skills match `.agents/skills` and
`~/.claude/skills`. Live check pending: Exophase page matches and rarity for Asura's Wrath (PS3
Recomp) and Sonic Unleashed (Xbox 360 Recomp).

## Project Dream bundled list, icons and rarity - 2026-11-30

Preserve the bundled `projectdream` entry in `NativePortDefinitions.json`: all 46 achievements
(ids, English names and descriptions from the game's strings, v1.10.1, contributed in #93),
each with an Exophase picture id (`icon`) and a `globalPercent` rarity snapshot taken from
Exophase's `sonic-dream-team-apple` list on 2026-11-30 (matched by name, one to one; in-game
wording kept where Exophase differs). `PortIconBase` maps `projectdream` to
`https://m.exophase.com/apple/awards/m/` (confirmed with one icon fetch). The "no bundled list"
error is gone; an install `achievements-schema.json` or a Local Overrides definitions file still
replaces the list. `JsonSchema` reads `globalPercent`/`percent`/`rarity` (`JsonPercent`: number,
`"12.5%"`, `"12,5"`, 0-100 only) into `NativeAchievement.Percent`, which
`LocalSavesProvider.NativeSources` maps to `GlobalPercentUnlocked` and the rarity tier, so any
native definitions file can carry rarity. `THIRD-PARTY.txt` names the game strings and Exophase
as sources.

Refreshed against the unchanged v4.3.4 baseline (`3aa335410848f621e50088e4c92acd2befd2d0e6`).
Release rebuild passed and all 94 native source tests passed. Clean three-way preflight and
actual replay on a fresh v4.3.4 clone passed (274 overlays, three localization recipes); all
2879 non-protected paths matched the working tree (newline normalized), and the bundle skills
match `.agents/skills` and `~/.claude/skills`. Live check pending: a Project Dream refresh
showing the icons and rarity badges.

## v4.3.4 integration - 2026-11-29

Integrated upstream v4.3.4 (`3aa335410848f621e50088e4c92acd2befd2d0e6`) with the
in-place Update; v4.3.4 is the pending merge parent. The fork extension and helper
versions are `4.3.4.1`. Upstream added controller hotkeys (a controller capture column in
Hotkey settings), page links in game search results, default tag icons with the names/icons
cell rule, refresh could-not-run notices as Playnite notifications, and grid/category fixes.

Conflicts resolved:
- Localization: upstream removed the unused `LOCPlayAch_Settings_ProviderAuth` from
  `de_DE.xaml`; the fork recipe entry (`{0}-Authentifizierung`) was dropped to follow upstream.
- Helper version files (`Helper/Properties/AssemblyInfo.cs`, `Helper/app.manifest`) set to `4.3.4.1`.
- `Views/Settings/General/HotkeySettingsSection.xaml`: kept upstream's new controller buttons
  and `IsEnabled` bindings; the keyboard capture buttons keep the fork's `MinWidth="150"`
  without the fixed `Width="150"` (all seven rows).

Tooling notes: the localization conflict throws during validation, before the patch, leaving the
upstream tree with MERGE_HEAD; after fixing the recipe, `Apply-ForkBundle.ps1 -AllowDirty`
continued from there. The three-way dry-run reported clean, but the real apply then left the
hotkey and helper conflicts and stopped before overlays and localization;
`-ResumeAfterConflict` copied them after resolution.

AWN `main` was still at `f9903eb` (3.12.8), the last compared commit; nothing new to port.

Validation: Release rebuild passed (0 errors); 6423 of 6426 tests passed, one skipped, and the
same two upstream failures (`DayCounts_...`, `BundledToastTemplate_...`). Exported against
v4.3.4 (274 overlays, three localization recipes); clean three-way preflight and actual
replay on a clean v4.3.4 worktree passed, and every non-protected path matched the working
tree (newline normalized). Bundle skills match `.agents/skills` and `~/.claude/skills`.
Among protected files only `source/extension.yaml` changed (plus the user's README changelog
line). Live Playnite checks remain for every Santodan-Fork sub-tab, Hotkey settings with the
controller column and long key combos, and Steam authentication.

## Project Dream native source - 2026-11-29

Preserve the `projectdream` native source (Sonic Dream Team, #93) in `NativeSourceReader`,
`NativeSourceConfiguration`, `NativeLocationDiscovery` and `NativeLocationFiles`. It is
detected from `ProjectDream.exe` and reads `<install>/PCSaveData/achievements.txt`, one
unlocked id per line with no dates; ids match exactly or by the part after the last dot
(`arcadeFTUX.Day_Dreamer2`). There is no bundled list: definitions come from
`<install>/achievements-schema.json` or a per-game JSON definition file. Without one
`LoadSchema` throws on purpose, because unlocked-only rows would show the game as complete
and could fire completion notifications. Bundle a list in `NativePortDefinitions.json` once a
full one is available. Four regression tests cover id lines, prefixed ids, a torn line, and
detection with and without definitions.

Refreshed against the unchanged v4.3.3 baseline (`94b75cf11bace4e1253133a5f451e808f499dfd9`).
Release rebuild passed and all 92 native source tests passed. Clean three-way preflight and
actual replay on a fresh v4.3.3 clone passed (274 overlays, three localization recipes); all
438 captured non-protected paths matched the working tree (newline normalized), the four
`projectdream` source files and tests were present, and the bundle skills match
`.agents/skills`. Live check pending: the real game.

## PS3 Recomp save discovery and tick unlock times - 2026-11-29

Preserve the PS3 Recomp changes for #93 in `NativeSourceReader`. `Ps3Saves` reads the
trophies folder `installer/launch.txt` declares (`cwd=`, `env=PS3_GAMEDATA_ROOT=`, as AWN's
`ps3Recomp.js`), then `gamedata/trophies`, `user/trophies` (Asura's Wrath - Vajra), then
any `trophies` folder up to three levels down. `Ps3MatchingSet` keeps the set named by the
selected TROPHY.TRP's NPWR id when several exist. `Ps3Tick` reads `tick` (microseconds
since 0001-01-01 UTC) when no Unix `timestamp` is present. `Detect` also accepts
`installer/launch.txt`, and an existing NPWR json only after the PS4 check and without
`sce_sys`. Four regression tests cover tick, `user/trophies`, launch.txt and nested folders.

Refreshed against the unchanged v4.3.3 baseline (`94b75cf11bace4e1253133a5f451e808f499dfd9`).
Release rebuild passed and all 88 native source tests passed. Clean three-way preflight and
actual replay on a fresh v4.3.3 clone passed (274 overlays, three localization recipes); all
438 captured non-protected paths matched the working tree (newline normalized) and the bundle
skills match `.agents/skills`. Live check pending: a real PS3 Recomp port
(Asura's Wrath - Vajra) without a save override.

## Local Steam Community language and schema token - 2026-11-25

Preserve two Local schema fixes for #96. Steam now redirects
`/stats/{appId}/achievements?l=<lang>` to `/achievements/{appId}` and drops the language,
so the English Community text was merged over the localized schema. Both Local Community
fetches go through `GetSteamCommunityAchievementsHtmlAsync` (direct URL plus the
`Steam_Language` cookie). The Local schema token (`SteamDataProvider` wiring of
`SteamApiTokenService.GetSessionTokenAsync`) falls back to upstream's v4.3.3 client-token
session when the store token request returns 403.

Refreshed against the unchanged v4.3.3 baseline (`94b75cf11bace4e1253133a5f451e808f499dfd9`).
Clean three-way preflight and actual replay on a fresh v4.3.3 clone passed (274 overlays,
three localization recipes); all 438 captured non-protected paths matched the working tree
(newline normalized) and the bundle skills match `.agents/skills`. Release rebuild passed and
432 Steam/Local tests passed. Live check pending: a non-English Local refresh of a game with
Steam translations (for example Injustice 2).

## v4.3.3 integration - 2026-11-25

Integrated upstream v4.3.3 (`94b75cf11bace4e1253133a5f451e808f499dfd9`) with the
in-place Update; v4.3.3 is the pending merge parent. The fork extension and helper
versions are `4.3.3.1`. Upstream added Year in Review (Overview button, opt-in file,
release-date gate), theme tag stats (`TagStats`/`TotalTagStats`), the Steam client
token read fix and Showcase friend-pick export fixes. The bundle patch applied
cleanly except for the helper version files (`Helper/Properties/AssemblyInfo.cs`,
`Helper/app.manifest`), resolved to `4.3.3.1`. No fork hook needed porting.

AWN `main` was still at `f9903eb` (3.12.8), the last compared commit; nothing new to port.

Validation: Release rebuild passed (0 errors, the existing CS0649 warning); 6392 of
6395 tests passed, one skipped, and the same two upstream failures as v4.3.2
(`DayCounts_...`, `BundledToastTemplate_...`). Exported against v4.3.3 (274 overlays,
three localization recipes); clean three-way preflight and actual replay on a clean
v4.3.3 clone passed, and all 479 captured paths matched the working tree (newline
normalized). Among protected files only `source/extension.yaml` changed. Live Playnite checks
remain for every Santodan-Fork sub-tab, the Overview with the new Year in Review button,
and Steam authentication.

## v4.3.2 integration - 2026-11-23

Integrated upstream v4.3.2 (`9ae07a4dcae40c13c9c6246ba3598e9414f0766f`) with the
in-place Update; v4.3.2 is the pending merge parent. The fork extension and helper
versions are `4.3.2.1`. Upstream replaced the overview/theme read side with resolved
SQL reads (`AchievementQuery`, `PagedRows`, `AchievementDataFeed`), deleted
`LibraryProjectionService` and the overview warm, and moved settings tabs and theme
discovery to lazy, shared builds. Resolved 19 conflicted files and ported the fork onto
the new model:

- Overview: the Achievements grid is upstream's paged query; the fork's saved custom
  sort and Display/source order map into `ApplyRecentSort` (one query column, so an
  additive click sorts by that column alone). The sidebar All Achievements tab keeps its
  control-bar filters and additive sorts, reading its rows through `CacheReads.Reads`
  only while shown (`OverviewViewModel.SantodanSidebarAll.cs`).
- Notification scores read summary rows; the fork cache is invalidated by
  `Feed.AchievementDataChanged`.
- Theme discovery keeps both theme roots and the fork native/repair detection inside
  upstream's `CreateThemeInfo`; `ThemeDiscoveryCache.Scan` uses `DiscoverDefaultThemes`,
  and the fork migration service refreshes the shared cache.
- Settings: upstream's new tab-change guard dropped `ForkSettingsTabControl` events and
  left Platforms, Achievement Notification and Theme Migration empty without any
  conflict or log entry. The guard now admits the nested fork tab strip, and selecting
  Santodan-Fork builds its current sub-page.
- No longer applicable: `BuildOverviewOnDemand` and `SuppressCustomPollingOverviewWarm`
  (no warm to gate). The legacy Local user predicate is not in upstream's new read SQL.

Tooling fixes found by this update: Export compared Git-read (LF) baselines with raw
CRLF files, so untouched multi-line strings became localization entries (24 removed by
this export) and blocked keys upstream later removed; values now compare
newline-insensitively in Export and Apply, and Apply skips entries equal to their base.
Apply now names patch targets the checkout lacks (files deleted upstream) instead of
letting `git apply` reject the whole patch with `does not exist in index`.

Validation: Release rebuild passed (0 errors); 6339 of 6342 tests passed, one skipped,
two failures are upstream tests in unchanged upstream files (`DayCounts_...` buckets by
local calendar day, `BundledToastTemplate_...` cannot resolve `RoundedClip` in the test
host). Exported against v4.3.2; preflight and actual replay on a clean v4.3.2 worktree
matched the working tree (localization files after removing redundant `xmlns` noise the
old recipes had written). Live Playnite checks remain for the Overview sorts and sidebar
tab, notification score totals, theme migration, and every Santodan-Fork sub-tab.

## Native emulator and PC-port sources, locations and icons - 2026-11-20

Preserve the fork's native Local readers for KytyPS5, PS3/PS4/Xbox 360
recompilations, MarkerPatch, MadnessPatch and the supported Nintendo PC ports.
The refresh includes per-source settings menus under Emulators and PC ports &
community patches, shared native/Quiver folders, Kyty.ini and user selection,
per-game Local Overrides and inspection, profile/trophy-set isolation, native
definition/icon extraction, optional cached Xbox definitions, and original
console/custom/borrowed menu icons. Retain managed-image Save/Cancel behavior,
the scoped navigation/converter hooks, regression coverage, setup guide and all
definition/icon attribution and license files. Supported formats and remaining
limitations are documented in `NATIVE_SOURCES_GUIDE.md`; this is not full AW Next
format parity. The feature checklist records the integration boundaries.

Refreshed the complete working tree against the unchanged v4.3.0 baseline
(`804cf50d641d7b68dd5c23dbbe6b104114deb8a0`). No upstream fetch or integration was
performed. Clean preflight and actual replay passed in a unique temporary local
clone at that exact commit: 262 overlays, three localization recipes, component
hash checks and replay protected-file checks passed. All 426 compared captured
implementation/overlay paths matched the working tree byte for byte, including
binary console icons; all 39 localization dictionaries matched by keyed entry.
Working README, add-on identity, extension and installer manifest hashes stayed
unchanged. The real Git index and merge state were unchanged; nothing was staged,
committed or pushed, and historical validation snapshots were not modified.

Implementation checks earlier in this session: the required Release rebuild
passed with zero errors and the two existing compiler warnings (four emissions),
and 70 focused native-source/icon/polling checks passed after the custom-icon
changes. This maintenance refresh validated export and replay; it did not rerun
the production build or install the package. Real-game/Playnite checks remain
pending for launcher layouts, settings, profiles, unlock notifications and icon
appearance/persistence.

## v4.3.0 integration - 2026-11-17

Integrated upstream v4.3.0 (`804cf50d641d7b68dd5c23dbbe6b104114deb8a0`)
and set the fork extension and helper versions to `4.3.0.1`. Resolved 19 shared
source/test conflicts while preserving the fork's Local menus, custom polling,
notification capture, settings, database hooks, and theme adapters. Adapted the
fork tagging call to upstream's SyncAll API. Native theme modernization coexists
with mixed-theme, Solaris Local-list, PS5 progress/rank, and existing-backup
repairs. Existing fork Overview filters now use upstream's stable progress keys,
with upstream control-bar state taking precedence after it has been saved.
Removed newline-only localization overrides so upstream's changed wording and
removed keys survive. Retained English labels still referenced by fork controls.

The required Release rebuild passed with zero errors (four warning emissions,
two distinct compiler warnings). The full regression suite passed: 6,078 passed,
eight skipped, no failures. After the final theme/filter adjustments, 272 focused
tests passed and the Release rebuild passed again. All three PS5 recovery,
progress-bridge, and achievement-state scripts passed. Updated test assumptions
for the shared Points label, four-component fork helper version, and invariant
numeric rarity fixtures; the latter had generated invalid JSON on decimal-comma
systems. No unrelated Battle.net production behavior was changed.

Refreshed the bundle explicitly against v4.3.0. Clean preflight and actual replay
passed in an isolated checkout of that exact commit: 230 overlays, three
localization recipes, all component hashes, and replay protected-file checks.
All 391 captured paths matched byte for byte; all 39 localization dictionaries
matched by entry. Working README, add-on identity and installer manifest hashes
remain unchanged; only the authorized extension version changed among protected
files. The pending upstream merge parent is retained, with no staged changes,
commit or push. Live Playnite checks for settings, account switching, unlock
notifications/captures, custom data and theme behavior remain pending. No package
was installed and historical validation snapshots were not changed.


## PS5 detail header correction when reopening hidden panels - 2026-11-15

Preserve the progress adapter's `IsVisibleChanged` subscription alongside its
context-change subscription. Reused detail panels can restore original header
bindings while hidden without raising Loaded or changing DataContext. Recheck
progress when the controls become visible, before rendering, rather than waiting
for background discovery. Unsubscribe on unload and retain the fallback scan.

Refreshed against the unchanged v4.2.1 baseline
(`4b2f60f29aaa5a393664245547886262952b85c1`). Clean preflight and actual replay
passed in a temporary baseline checkout: 230 overlays and three localization
recipes, with component hashes and protected-file checks passing. All 387 compared
source/overlay paths matched after text newline normalization where necessary.
Working protected files and the real Git index remained unchanged.

Implementation validation earlier in this session: the reused-panel regression
failed before the fix and passed afterward without discovery or context
replacement. Both PS5 regression scripts and the required Release rebuild passed
(zero errors, two existing warnings). Confirmation from the affected user remains
pending; the test establishes a matching failure mode, not a confirmed reproduction
of their exact session. Historical validation snapshots were not modified.

## Solaris missing Local preset list - 2026-11-12

Preserve Local provider list migration independently of the preceding theme
comment. Solaris uses `<!-- List: HoyoverseGames -->`; requiring the older
`List//HoyoverseGames` comment added Local setters without their named list and
prevented the theme from loading. Re-migration must create the missing list in
an already partially migrated theme. Regression coverage includes both comment
formats and an absent comment, plus repeat-migration idempotence.

Refreshed against the unchanged v4.2.1 baseline
(`4b2f60f29aaa5a393664245547886262952b85c1`). Clean preflight and actual replay
passed in an isolated temporary checkout: 230 overlays and three localization
recipes, including component hashes and protected-file checks. All 387 compared
captured files matched, normalizing text newlines where necessary. Working
protected files and the real Git index remained unchanged.

Implementation validation earlier in this session: 20 focused migration tests
passed and the required Release rebuild passed with zero errors and two warnings.
The installed Solaris XAML was repaired with a backup; the owner confirmed the
theme now opens. The updated plugin build has not been installed. Historical
validation snapshots were not modified.

## Immediate PS5 progress adaptation for late game contexts - 2026-11-12

Preserve `Ps5TrophyProgressBridge` context-change subscriptions for loaded text
and progress-bar controls in migrated themes. Late or recycled game contexts
must trigger adaptation immediately instead of waiting for the one-second
discovery fallback. Loaded handlers also receive handled events. Remove context
subscriptions on unload and restore them on reload; retain the fallback scan.

Refreshed against the unchanged v4.2.1 baseline
(`4b2f60f29aaa5a393664245547886262952b85c1`). Clean preflight and actual replay
passed in an isolated temporary checkout: 230 overlays and three localization
recipes, with hashes and protected-file checks passing. All 387 compared
source/overlay paths matched after text newline normalization where necessary.
Working protected files and the real Git index remained unchanged.

Implementation validation in this session: required Release rebuild passed with
zero errors and two existing warnings. Both PS5 achievement-state and progress
bridge scripts passed, including late context adaptation without discovery and
unload/reload subscription cleanup. Live verification of the reduced zero-to-data
flash remains pending. Historical validation snapshots were not modified.

## Local Offline Cache - 2026-11-11

Preserve Local > Offline Cache and its crossed-out Wi-Fi tab icon. Both
`UseOfflineCachedSchemas` and `SkipUnavailableSchemaNetwork` default to enabled;
settings use the normal edit copy, Save/Cancel behavior and polling configuration
invalidation. Valid explicit custom schemas bypass online definition/category
lookups without changing per-game settings. Other Local games automatically fall
back to persistent definitions separated by Steam App ID, language and source
preference, with unlock state read from local progress files. Preserve internal
schema metadata, cached icon resolution, and persisted name-resolved identities
for manual/LumaPlay games. Refresh online once to prepare the cache; unavailable
icons are not downloaded during cached-schema refreshes. The short connectivity
check is shared for 30 seconds and skips schema requests when unavailable.

Refreshed against the unchanged v4.2.1 baseline
(`4b2f60f29aaa5a393664245547886262952b85c1`). Clean three-way preflight and actual
replay passed in a temporary baseline clone: 230 overlays, three localization
recipes, component hashes and replay protected-file checks passed. All 387
captured paths matched the working tree after text newline normalization; all 39
localization dictionaries matched by entry. Release manifests and the real Git
index were unchanged. A concurrent root README changelog edit was preserved and
remains excluded from replay. Implementation validation earlier in this session:
required Release rebuild passed, and 11 focused cache/settings regression tests
passed. Live offline game-session/notification verification remains pending.
Historical validation snapshots were not changed.

## Fork release notification startup recovery - 2026-11-11

Preserve construction of `ForkReleaseMonitor` after `NotificationPublisher` and
its background call from `OnApplicationStarted` in `PlayniteAchievementsPlugin`.
Persist the notified version through `PersistSettingsForUiSilently`. The missing
startup wiring prevented the existing GitHub manifest check and clickable fork
release notification from running (issue #91). Keep the notification enablement
and per-version deduplication behavior; do not enable upstream release monitoring.
`ForkReleaseStartupTests` guards the integration against future plugin rewrites.

Refreshed against the unchanged v4.2.1 baseline
(`4b2f60f29aaa5a393664245547886262952b85c1`). Clean three-way preflight and actual
replay passed in a temporary baseline checkout: 227 overlays, three localization
recipes, component hashes, and protected-file checks passed. All 384 compared
captured files matched, normalizing text newlines where needed. Working protected
files and the real Git index were unchanged. The implementation's Release rebuild
and one targeted regression test passed earlier in this session. Live notification
verification in Playnite remains pending. Historical snapshots were not changed.

## All-games theme achievement query fix - 2026-11-10

Preserve the `Games g` join inside the achievement-details `LatestProgress` CTE
in `SqlNadoCacheStore.LoadAllCurrentUserGames`. Its shared current-user/legacy
Local predicate references `g.ProviderKey`; omitting the join causes SQLite to
reject the query and theme loading to receive an empty result. The regression
test executes the production CTE and verifies latest personal progress, legacy
Local inclusion, friend exclusion, and empty-cache-key exclusion.

Refreshed against the unchanged v4.2.1 baseline
(`4b2f60f29aaa5a393664245547886262952b85c1`). Clean three-way preflight and actual
replay passed in a temporary baseline checkout: 226 overlays, three localization
recipes, component hashes, and protected-file checks passed. All 383 compared
implementation/overlay files matched, normalizing text newlines where needed.
Working protected files and the real Git index were unchanged. Implementation
validation in this session: 18 targeted SQL tests passed, and the required Release
rebuild passed with zero errors and two warnings. Live theme verification in
Playnite remains pending. Historical validation snapshots were not changed.

## PS5Core 0.9.9 Local achievements compatibility - 2026-11-10

The clean installation's PS5Core log reports `no such column: ad.CategoryType`.
Preserve empty Local detail-list recovery from hydrated fork data in
`Ps5AchievementStateSynchronizer`, including metadata, unlock dates, user filters,
and filter/sort refresh. Do not add legacy database columns or patch PS5Core.dll.
Preserve migration of the new `AchievementsViewModel.GameSlots` ItemsControl and
runtime progress bindings for `GameAchievementsItem` rows outside a ListBox.
The adapter remains enabled by the migrated active theme's marker.

Refreshed against the unchanged v4.2.1 baseline
(`4b2f60f29aaa5a393664245547886262952b85c1`). Clean three-way preflight and actual
replay passed in a temporary baseline checkout: 226 overlays, three localization
recipes, component hashes, and protected-file checks passed. All 382 compared
source/overlay paths matched after text newline normalization where necessary.
The complete export also includes the existing repository skills/source map and
`opencode.json`. Working protected files and the real Git index were unchanged.

Implementation validation earlier in this session: required Release rebuild
passed with zero errors and two existing warnings; achievement-state recovery,
native game-slot progress against the clean install's PS5Core 0.9.9 assembly, and
the existing progress-bridge regression script passed. Live Playnite verification
remains pending after installing the build, reapplying theme migration, and
restarting. Historical validation snapshots were not changed.

## Explicit Local App ID override takes precedence - 2026-11-08

Preserve the `!isAppIdOverridden` guard in `LocalSavesProvider.GetAchievementsAsync`:
an explicit user App ID override must also select the Steam schema App ID.
Steam links and notes may resolve the schema App ID only when no explicit
override is active.

The bundle was refreshed against the existing upstream v4.2.1 baseline, including
the Local provider overlay hash. Clean three-way preflight and actual replay
passed on a temporary v4.2.1 checkout: 220 overlays, three localization recipes,
component hashes and protected-file checks passed. The replayed Local provider
matches the working source byte for byte. Live Playnite verification remains
pending. The existing historical validation snapshot is not used by bundle replay.

## Local refresh completion and automatic capstones - 2026-11-07

Preserve Local's completed-game reporting for normal refreshes as well as custom
polling. `RecordSantodanPollingRefresh` must record every successful write without
checking `SantodanPollingScope.IsActive`, and `LocalSavesProvider.RefreshAsync`
must return that summary in its `RebuildPayload` in both modes. Keep recording
after `onAchievementsUpdated` succeeds. Previously normal refreshes saved data
but reported zero refreshed games, leaving automatic capstone generation and
maintenance with no game IDs after clearing and refreshing achievements.

The required Release rebuild passed with zero errors and two existing warnings.
Live clear/refresh verification in Playnite remains pending. Preserve the existing
one-time generation markers and intentional capstone deletion behavior.

Bundle verification passed clean three-way preflight and actual replay onto a
temporary v4.2.1 checkout: 220 overlays, three localization recipes, component
hashes and protected-file checks passed. Both changed Local provider files
matched the working fork after newline normalization. The export also reflects
the existing removal of `UPSTREAM_V4.0.1_CONFLICT_REVIEW.md`.

## Experimental Performance controls and restore defaults - 2026-11-07

Santodan-Fork > Performance now has an Experimental badge and a fixed notice
above the scrolling settings. Preserve the two-row Grid: notice/reset controls
in the Auto row, options in the star-sized ScrollViewer row. The notice describes
as-is use, appearance/loading tradeoffs and restoring defaults when troubleshooting.

The Restore defaults button resets exactly the 24 settings on this tab, through
`Services/Settings/ForkPerformanceDefaults.cs`, using the Local provider edit copy.
It must not persist immediately: Save applies and Cancel discards. Other Local
settings and General Debug mode remain intact. Startup/artwork/cache changes need
a Playnite restart for a clean comparison. Keep reset coverage synchronized with
all checkbox and slider bindings when adding options.

Additional controls preserve existing behavior by default:

- Browser startup: defer Steam CEF cookie loading (off) and preload the fork
  WebView2 notification browser (on). Cookie deferral preserves authenticated
  requests, including direct token resolution without a session probe. CEF and
  WebView2 are separate engines; these switches do not disable required browser
  authentication or metadata requests.
- Background work: build overview data on demand (off); preload Steam-user menu
  choices (on); watch capture folders for external changes (on); defer scheduled
  refreshes during gameplay (off). Deferred scheduler checks resume within about
  15 seconds, re-evaluate staleness, and are cancellable on shutdown. Live polling,
  manual/game-close refreshes and already-running refreshes are unaffected.
  Disabling capture watchers requires restart; extension writers still invalidate
  their game data, and reopening the viewer rescans external changes.
- Artwork/previews: static WPF artwork (off), manual fork notification previews
  (off), release inline previews when leaving the page (off), and reduced fork
  notification effects (off). Static WPF artwork does not suppress animated images
  embedded in custom HTML templates. Reduced effects simplify WPF window
  transitions/shadows/outlines and CSS effects in generated SAN documents; custom
  scripts may still run. Saved appearance settings must not be overwritten.
- Memory: animated WebP cache budget 8-128 MB (default 128), and decoded-sound cache
  0-60 seconds (default 60). Cache budgets do not bound total process RAM: visible
  animation frames and active sound playback retain their own data. Smaller
  caches can trade memory for repeated decoding. Zero sound cache skips decoded
  clip retention and preload decoding. Preserve the helper process launch argument
  `--sound-cache-seconds`, its bounded parsing and the updated helper EXE in the
  package; the helper does not load Playnite provider settings itself.

The inline preview-loop timer now stops unconditionally on page unload. Optional
preview release also prevents hidden property changes from rebuilding inline
content. Manual mode suppresses queued automatic popups and replay loops while
retaining explicit Preview/Test actions.

Fork behavior is in Santodan partial/helper files; shared files contain routing
hooks. Preserve `ForkUiPerformance` for WPF image choices, the notification
browser/effects and legacy preview partials, Steam HTTP performance partial,
plugin startup partial, capture watcher partial, background updater partial,
`GameplayRefreshDeferral`, and the overview warm-up helper. Default-off behavior
must retain upstream behavior; do not disable schema upgrades or data migrations.
All controls remain under Santodan-Fork rather than upstream settings tabs.

The user-facing meanings, defaults, suggested configurations and reset/restart
instructions are in `LOCAL_PROVIDER_TROUBLESHOOTING.md`, below Collecting useful
diagnostics. README links are protected from bundle replay and stay manually
maintained. Version/release manifests are also protected.

Validation already completed for the implementation: 41 targeted background/cache
and settings tests passed; 66 targeted image, sound protocol, preview-resource
and settings tests passed; five reset/settings tests passed. These runs overlap
and must not be added together. Release rebuilds succeeded with zero errors and
two existing warnings. The package ZIP passed integrity checking and contains the
sound helper's cache argument. All 24 setting bindings and reset assignments match;
header/scroll row placement and XML were checked. Live layout, notification,
artwork, sound and memory comparisons for the newest options remain pending.

Bundle verification passed clean three-way preflight and actual replay onto the
existing v4.2.1 baseline (`4b2f60f29`): 221 overlays, three localization recipes,
component hashes and protected-file checks passed. All 377 compared working-fork
paths matched after newline normalization, including previously untracked helper
and test files. Validation used a temporary worktree; no snapshot is bundled.

## Account-free SteamHunters definitions for Local - 2026-11-05

Preserve the public SteamHunters schema path introduced after the v4.2.1
integration. SteamHunters metadata matching must not call the authenticated
`SteamManualSource.GetAchievementsAsync`. It reads public definitions through
`SteamHuntersApiClient.SantodanSchema`, with the existing browser transport,
request pacing and retries. Public definitions are English and must not be
marked as localized when the plugin language differs.

Local's **Prefer SteamHunters first (no login required)** selection tries those
definitions before any Steam authentication probe, including when an authenticated
schema was previously cached. **Prefer Steam sources first, then SteamHunters**
retains its Steam attempt and account-free SteamHunters fallback. Preserve the
Local settings wording, provider routing partial, schema parser and regression
tests. Achievement definitions must not import another user's unlock state.

Validation of the implementation: required Release rebuild succeeded and all
42 SteamHunters tests passed. Live no-account refresh verification in Playnite
remains pending. The bundle continues to target upstream v4.2.1; protected
release manifests are excluded.

Bundle validation passed clean three-way preflight and actual replay onto a
separate upstream v4.2.1 checkout: 208 overlays, two localization recipes,
component hashes and protected-file checks passed. All nine SteamHunters
implementation/test files match the replay after newline normalization. Unrelated
workspace changes were excluded from this bundle refresh.

## Upstream v4.2.1 integration - 2026-11-04

Updated to upstream tag `v4.2.1` (`4b2f60f29`), preserving the fork identity and
setting `source/extension.yaml` to `4.2.1.1`. InstallerManifest.yaml remains unchanged.
The original bundle failed preflight; shared conflicts were resolved through a
normal uncommitted merge, then the refreshed bundle completed the Update resume.

The integration retains fork account selection, Local polling and diagnostics,
RetroAchievements subset selection, unlock deduplication, custom tabs and saved
overview filters alongside the upstream metadata, tags and notification changes.
SteamHunters cache hooks follow its new metadata namespace and retain category
kinds and tags without replacing fresh progress. Custom-data schema 10 applies
the upstream category/tag migration to existing fork schema 9 files.

Validation: the required Release rebuild and package ZIP check passed. The full
suite passed 5,668 tests with eight skipped. The refreshed bundle applied cleanly
to a separate v4.2.1 checkout (205 overlays and two localization recipes). English
localization checks passed. Live Playnite verification remains pending. Changes
are uncommitted, with v4.2.1 retained as the pending upstream merge parent.

## Optional polling performance controls and diagnostics - 2026-11-04

Santodan-Fork > General owns Debug mode. Santodan-Fork > Performance owns
custom Local polling and the optional resource controls from the CPU investigation.
The full option/default/scope table and test instructions are in
`docs/ForkPerformanceOptions.md`, included in the bundle overlay.

Preserve these fork-owned implementations when merging upstream:

- `SantodanLocalPolling`, fingerprint gate, directory cache, and startup-baseline
  store: skip unchanged Local refreshes, preserve the configured interval, and
  optionally reuse validated startup data and achievement-file discovery.
- `SantodanPollingConfiguration`: fingerprint source-relevant settings without
  serializing notification templates and unrelated settings on each poll.
- `SantodanPollingScope`: isolate the custom async refresh path and per-poll
  discovery results. Its lifetime includes monitor reconfiguration; nested and
  concurrent upstream work must not inherit another poll's discovery results.
- `RefreshRuntime.SantodanPolling`: optional Local-only authentication preflight,
  including second-chance probes. Never mark remote accounts authenticated.
  Manual refreshes and upstream polling retain their original preflight.
- `LocalSavesProvider.SantodanDiscovery`: optional reuse of identical folder
  resolutions within one poll, including negative results. The original resolver
  body remains `TryResolveLocalFolderUncached`; the wrapper delegates directly
  when disabled. Configuration/provider/game changes separate entries. Results
  expire at the end of the poll, so missing files are searched again next poll.
- The optional waiting-source check attempts fingerprints even when an expected
  achievement file is missing. Available supported sources can skip unchanged
  refreshes; unknown fingerprints always retain the full-refresh fallback.
- SteamHunters metadata reuse, notification-summary caching, deferred overview
  precomputation, and theme-content caching remain individually controlled.
  Theme-content caching applies only to the fork Theme Migration page.
- Debug-only polling stages, CEF caller tracing, and optional process/thread CPU
  sampling remain disabled during normal use. Sampling adds its own overhead.

The three latest switches default off: Limit authentication checks to Local;
Check available sources while waiting for an achievement file; Reuse folder
discovery within each poll. Each requires custom Local polling. Do not change
upstream defaults or add these controls to upstream settings tabs. Shared files
retain only the necessary routing hooks; fork behavior lives in partial/helper
files. The overview's original loading animation remains restored.

Evidence: the supplied affected-user recording had 25 full fallback polls with
unavailable fingerprints, each initiating a Steam browser authentication check.
PerfView attributed about 12.47 CPU seconds inclusively to FindLocalFolders and
2.00 seconds to CEF out of 20.71 total process CPU seconds. These are sampled CPU
times, not elapsed time, and must not be compared as a controlled benchmark
against a different machine/game.

The developer's 2026-11-04 runtime recording with the options enabled showed no
sampled full Local refreshes or Steam authentication probes during the idle
section, with lightweight fingerprint checks instead. Idle memory stayed near
344 MB. psrecord's largest idle peak was 9.3%; most remaining peaks were 4.7% or
less. The user reported a maximum of 0.3% in Task Manager during idle. These use
different CPU scales and sample windows. Unlocks began at about 70 seconds,
after which full Local refresh work appeared. A 52.9% psrecord startup peak
remains separate. This supports an improvement on the developer's machine, not
proof that every spike or the affected user's case is resolved.

Validation: 111 targeted tests passed; the required Release rebuild succeeded
with zero errors and existing warnings. The package ZIP integrity check passed.
Affected-user runtime retesting and independent A/B comparison of each switch
remain pending. No release/version manifest changes are part of this update.

The refreshed bundle passed clean three-way preflight and actual replay onto
upstream v4.1.1 (`002eaa8b2`): 205 overlays, two localization recipes, component
hashes, and protected-file checks passed. All 347 compared non-protected,
non-localization fork paths matched the replay after newline normalization.
Validation used a temporary worktree; no validation snapshot is bundled.

## Missing English labels - 2026-11-01

The localization recipes now preserve the Default sort label and 55 additional
labels missing from US English. Four Epic local-save labels were also added to
British English. Existing British English labels and source fallback text supply
the English wording. The source scan found no remaining missing complete literal
plugin keys; both English dictionaries passed XML, duplicate-key, and empty-label
checks. The Release rebuild passed with zero errors and two existing warnings.

The localization-only bundle update passed clean three-way preflight and actual
replay onto upstream v4.1.1 (002eaa8b2), with 174 overlays and two localization
recipes. The existing patch and overlays are preserved. Live Playnite label
verification remains pending.

## Steam Community achievement icons and hidden flags - 2026-11-01

The Local provider now reads the embedded `valve-ssr-data` schema on Steam's
new Community achievement pages. It preserves API names, unlocked and locked
icons, and explicit hidden flags, while retaining the existing legacy parser.
The bundled LocalSavesProvider overlay and its manifest hash match the source.

The Release rebuild and packaging passed. Parsing the captured Phantom Blade
Zero page recovered 66 achievements, 66 icon pairs, and 31 hidden flags;
wrong-app rejection and legacy-page fallback checks also passed. In-app refresh
verification remains pending.

Bundle validation passed clean three-way preflight and actual replay onto upstream
v4.1.1 (002eaa8b2), including 174 overlays, localization, component hashes, and
protected-file checks. The replayed Local provider matches the source byte for
byte. Validation used a temporary checkout.

## Memories folder and filename wildcards - 2026-11-01

Live Memories screenshots now use the wildcard writer for clean, notification,
and framed variants instead of the standard achievement-index filename writer.
Folder and filename tokens expand independently. Date/time tokens use the
reported unlock time converted to local time; recording templates use the same
reported time, falling back to the observed unlock time when unavailable.
The screenshot test-folder option expands tokens before appending the Test folder.

The refreshed bundle includes the three changed services and the new
MemoriesWildcardTests regression test. The fix passed its Release rebuild and
focused test. Bundle validation passed clean three-way preflight and actual
replay onto upstream v4.1.1 (002eaa8b2), including 174 overlays, localization,
component hashes, and protected-file checks. All four fix files match the replay
after newline normalization. Replay used a temporary checkout. Live capture
verification in Playnite remains pending.

## Upstream notification template and General sections - 2026-10-25

Santodan-Fork > Achievement Notifications > General offers **Use upstream
notification template**, disabled by default. Enabled, live unlocks use the
upstream toast and capture pipeline for screenshots and video overlays. Disabled,
the fork renderer remains active. The Test Notification action follows the
selection, and the setting survives JSON serialization.

General groups controls into Notification template, Live unlock detection, and
Notification delivery cards. Help text is shorter; debug logging is inside a
collapsed Troubleshooting expander. Fork-only delivery controls are disabled and
dimmed with the upstream template selected, with guidance to upstream settings.
This supersedes the flat General layout described in the 2026-10-23 entry.

Validation: required Release rebuild and three targeted settings tests passed.
The refreshed bundle passed clean three-way preflight and actual replay onto
upstream v4.1.1 (002eaa8b2), including 173 overlays, one localization recipe,
component hashes, and protected-file checks. All five changed source/test files
match the replay after newline normalization. Live Playnite verification remains
pending. Replay used a temporary checkout; no validation snapshot was added.


## Single custom notification and General layout - 2026-10-23

Santodan-Fork > Achievement Notifications > General now offers **Use a single
custom notification**. Disabled by default, it preserves separate achievement
overlays. Enabled, WPF and SAN reuse the visible overlay for the latest achievement
and restart its display time. Closing or incompatible overlays are replaced;
persistent settings previews remain separate. The option survives settings clone
and apply. Standard notification tabs have no UI changes.

General's delivery and notification options now align with the settings above,
without a nested card background or extra card padding.

Validation: the required Release rebuild and both settings round-trip tests passed.
Live Playnite verification remains pending. The refreshed bundle passed clean
three-way preflight and actual replay onto upstream v4.1.1 (002eaa8b2), including
173 overlays, one localization recipe, component hashes, and protected-file checks.
All six relevant notification/settings files match the replay after newline
normalization. Validation used a temporary checkout; no snapshot is included.

## Conditional notification text and settings visibility - 2026-10-23

`<achievementName>` now expands to the name alone. Progress is explicitly placed
with `<progress>`, `<progressCurrent>`, `<progressMax>`, or `<progressPercent>`.
Optional groups such as `<achievementName>[[ (<progress> -)]]` include their
spaces and punctuation only when every wildcard inside has a value.

The condition editor sits below the wildcards and above the first text row.
Choose a wildcard, has-value/empty, equals/not-equals/contains, or a numeric
comparison (greater than, at least, less than, at most). Combine conditions with
All/AND or Any/OR, apply to a selected range or an entire chosen row, and optionally
supply otherwise text. Example: `[[if <progressPercent> gte 50::Halfway::Starting]]`.
Comparisons ignore case; numeric comparisons accept a trailing percent sign and
use invariant numbers. AND binds more tightly than OR. Groups cannot be nested;
combine conditions or use separate groups instead. WPF, SAN, previews, and the
standalone HTML builder support the syntax. Missing progress does not cause an
empty expression to revert to default notification text. Saved templates stay intact.

Text buttons use automatic sizing; the preview action row wraps instead of
constraining its labels to fixed columns. Settings/provider labels wrap while
icon and custom content templates remain intact. Collapsible settings groups
have borders, a subtle background, and inner padding, including the condition
editor. The duplicate implicit Button resource introduced during sizing changes
was removed: both Achievement Notification and Theme Migration load the same
legacy control and previously failed with the duplicate-key XAML exception.

Validation: Release rebuilds passed; 15 focused notification tests and the
legacy-resource duplicate-key regression test passed. Five browser formatting
checks and 12 WPF button layout checks passed. The full legacy resource dictionary
loaded in WPF with all 30 resources and every style resolved/sealed. Compiled
settings/provider dictionaries load and expander border thickness/padding were
checked collapsed and expanded. Final visual verification in Playnite is pending.
The refreshed bundle passed clean three-way preflight and actual replay onto
upstream v4.1.1 (002eaa8b2): 173 overlays, one localization recipe, component
hashes, and protected-file checks. All 11 changed source/test/builder files match
the replay after line-ending normalization. No validation snapshot was added to
the repository; the replay used a temporary checkout.

## PS5 Experience rank badge compatibility - 2026-10-22

The migration now covers all 25 achievement ranks in PS5 Experience's badge
sections. Existing tier 1/2/3 artwork and triggers retain their meanings; ranks
4 and 5 use tier 3 artwork, and Master1-5 use the top platinum badge (Plat, or
Plat1 when the theme has no Plat image). Actual achievement ranks, scores, and
levels remain unchanged. This repairs issue #80: level 54 produces Silver5,
which previously matched none of the theme's visibility triggers.

Discovery detects the missing aliases in already migrated themes. Limited
migration applies the repair, including fullscreen themes, and repeat migration
adds no duplicate triggers. The existing selective backup/revert flow remains
available. Install the rebuilt extension, apply migration again, and restart
Playnite; reinstalling the theme is unnecessary.

The required Release rebuild and 16 focused migration tests passed, including
all-rank coverage, repeated migration, discovery, and backup restoration.
An in-memory migration of the installed theme verified exactly one badge for
each of 25 ranks in all five sections (65 aliases), valid XML, and idempotence.
The installed theme was not modified during this check. Live verification of
the reporter's environment remains pending. The refreshed bundle passed three-way
preflight and actual replay onto clean upstream v4.1.1 with 171 overlays,
localization, component hashes, and protected-file checks. All four changed
source/test files match the replay byte for byte. Validation used a temporary
checkout outside the repository; no additional validation snapshot is included.

## Progress row layout and editor defaults - 2026-10-22

Progress bar settings are grouped by row. Each row owns its all-around and
per-side margins plus **Space between bars** (default 6 pixels; 0 joins adjacent
bars). Margins move every bar in the row together. Hidden row leaders retain
shared margins, empty rows reserve no space, detaching copies row settings,
and removing the leader preserves them for surviving bars. Negative margins
remain available for deliberate overlap; zero spacing attaches progress rows
to occupied main content instead of unused fixed-height space.

Rows and individual bars have independent saved collapse states. New bar
editors default to collapsed; existing saved choices are preserved. Headings
and row selectors use a plain hyphen, for example **Bar 1 - Progress**.
WPF, SAN, the standalone builder, style slots, and JSON templates carry the
row settings. The SAN host also updates its height limits to accommodate bars.

The required Release rebuild and all 34 focused notification tests passed.
A browser check verified grouped editors, margin editing, and independent row
collapse. The refreshed bundle passed three-way preflight and actual replay onto
clean upstream v4.1.1 with 170 overlays, localization, component hashes, and
protected-file checks. All eight changed code/test/guide files match the replay
byte for byte. Interactive verification of the latest package in Playnite is pending.

## Custom notification provider filters - 2026-10-22

Custom live notifications now resolve the same provider/global notification policy
and saved per-game behavior overrides as standard notifications before dispatching
in-app messages, popups, or sound. Unlock, progress, and friend-unlock switches
are resolved independently; explicit previews bypass the filters. Screenshot and
recording event processing remains separate.

Platform filters follow the achievement provider. Steam games monitored through
Local use Local's notification switches, including when Local reads Steam appcache
stats. The reported Steam-game notification was confirmed in the installed log as
provider Local; no change to provider selection is needed.

The Release rebuild and 15 existing provider-policy tests passed during fix
verification. The refreshed bundle passed three-way preflight and actual replay
onto clean upstream v4.1.1 with 170 overlays, localization, component hashes,
and protected-file checks. The replayed notification publisher matches the
working source byte for byte.

## General notification preview counters - 2026-10-21

General's Show Notification action and the selected/all provider-style previews
now explicitly request settings-preview counters. They share the same counter
factory as the style popup and automatic preview: 16/100 for the individual
achievement, plus game completion, points, collection/prestige scores, and level
experience samples. Show Progress Bar hides only the individual sample bar.
Sample values are cloned per preview and never enter saved settings or live
unlock processing. Existing delivery modes and test sounds are preserved.

The Release rebuild and all 28 focused notification tests passed. New tests
cover every preview source, the hidden-individual fallback, and sample isolation.
The refreshed bundle passed three-way preflight and actual replay onto clean
upstream v4.1.1: 170 overlays, localization, hashes, and protected-file checks.
All five changed code/test/guide files match the working source byte for byte.

## Excluded-folder variables - 2026-10-21

Excluded folders accepts the same nine path variables and environment variables
as Custom folders, with shared cursor-insertion buttons and updated help text.
Exclusions expand per game for folder discovery and schema scanning; unavailable
details skip the path, and template exclusions bypass the shared discovery cache.
The Release rebuild, 13 variable tests, and production exclusion checks passed,
including per-game expansion, missing emulator context, descendant matching,
case-insensitive comparisons, and sibling preservation.

## Custom notification progress bar elements - 2026-10-21

The notification editor supports multiple independent graphical bars for
achievement progress, game achievement counts and points, collection/prestige
scores, and level experience. Bars share a row through the persistent
**Same row as** selector. Changing either linked bar's placement moves the row;
removing its leader preserves the remaining links. Previous-bar flags migrate
automatically. Unavailable counters hide their bar, automatic-width neighbors
expand, and empty rows reserve no height.

Caption/counter positions, alignments, fonts, sizes, colors, decorations,
outline, and shadow are independent. Gradient fill/track colors have Add color,
Pick, Remove, and alpha-capable hex fields. WPF draws effects behind sharp,
pixel-aligned foreground text; SAN paints stroke behind fill. Each bar's editor
can be collapsed, and its expanded state is saved. The preview checkbox
is labeled **Show Progress Bar**; it controls the individual sample counter,
while game/account sample bars remain available. Show Notification and automatic
preview share sample counters. The shared image picker is labeled
**Custom banner/background image**. Slots, import/export, and the standalone
HTML builder preserve the complete bar definitions.

The Release rebuild passed with no errors. All 26 focused notification tests
passed during feature verification. The refreshed v4.1.1 bundle passed both
three-way preflight and actual replay in an isolated checkout: 169 overlays,
localization recipes, component hashes, and protected-file checks. All 304 replayed
code/tool/test files match the working source; two differ only in Git-normalized
line endings. Interactive testing of the rebuilt package in Playnite remains pending.

The preview PNG under build is a diagnostic artifact, excluded from the bundle.

## Custom schema cache isolation - 2026-10-20

Applying a game's custom schema now replaces achievement rows on a separate
schema container instead of modifying the shared Steam schema cache. Clearing
or disabling the override therefore exposes the original Steam rows again,
including for other games that use the same app ID. Global percentages, groups,
and schema hash are preserved. Two regression tests cover cache isolation;
all eleven focused cache/progress tests and the Release rebuild passed.
Bundle preflight and actual replay against clean upstream v4.1.1 passed with
165 overlays. All three changed code/test files match after replay; protected
files, component hashes, and localization validation passed.

The local schema-inspection JSON under build is a diagnostic artifact and is
excluded from this bundle refresh.

## Custom notification progress - 2026-10-20

Custom text notifications carry each achievement's current and maximum progress.
Automatic name suffixing described in the original progress implementation has
been superseded by explicit placement and conditional text (2026-10-23 above).
Tokens include `<progress>`, `<progressCurrent>`, `<progressMax>`,
and `<progressPercent>`; the editor and HTML template builder expose them.
Per-notification settings copies preserve saved templates and keep progress
popups silent. Unlock events also carry their final counter when available.

The experimental cat schema, native-unlock aggregation, and schema-only test
script were removed. The existing Custom Schema editor and native numeric
`progress`/`max_progress` support remain. Nine focused notification tests pass;
live display of the final correction remains to be verified in Playnite.
The Release rebuild and clean v4.1.1 bundle dry run passed, including patch
preflight, 164 overlays, localization recipes, hashes, and protected-file checks.

## v4.1.1 integration - 2026-10-20

Fork-specific log calls append -Santodan to the logger name, for example
[PlayniteAchievementsPlugin-Santodan]. Upstream log calls retain their existing
names. The wrapper preserves severity, exceptions, and destination, reuses named
fork loggers, and avoids duplicate suffixes. The Release rebuild and seven logging
tests passed. That logging-only refresh excluded the then-ongoing custom-schema
experiment; the notification progress refresh above supersedes that exclusion.
The isolated logging-only Release rebuild and bundle dry run passed against
upstream v4.1.1, including 162 overlays, localization recipes, and component hashes.

Custom folders and Local save-folder/file overrides support {InstallDir},
{GameDirName}, {PlayniteDir}, {EmulatorDir}, {SteamAppId}, {GameName},
{ExecutableDir}, {RomDir}, and {GameId}, alongside environment variables.
Templates resolve per game; unavailable details skip that path. Override templates
remain stored as templates and resolve for reads and monitoring. Shared variable
buttons insert at the cursor or replace selected text in both input fields.
Automatic folders and variables use matching side-by-side reference tables with
descriptions, wrapping, and aligned headers. The Release rebuild, 13 targeted tests,
layout checks, and compiled WPF cursor-insertion checks passed. Live verification
of the final table layout remains pending.

The first settings tab is Santodan-Fork, containing General, Platforms,
Achievement Notification, and Theme Migration. General hosts cached-unlock
protection and the log tools; upstream General/Maintenance retains its upstream
content. Fork Platforms hosts Local and Steam's Secondary settings, while the
original Steam settings remain under the main Platforms tab. Local's General,
Import, and SuccessStory tabs use settings, download, and trophy icons; Secondary
uses an accounts icon. Steam import is a full-width section below Active account
with the same heading style. Release rebuilds and layout checks passed; live
verification of the final import layout remains pending.

The migration pages under Display and Themes use the upstream v4.1.1 layout,
retaining the two-way Revert selection fix. Fork migration controls remain in the
separate Theme Migration tab on the main settings page. The Release rebuild passed;
live page verification remains pending.

Installation discovery also finds nested steam_settings folders, including their
settings/stats subfolders, and lists each matching location. The nested search
respects excluded paths and skips directory links. The Automatic folders display
describes this behavior with a Bin\x64 example. Folder dropdown entries and source
path displays use the casing stored on disk with uppercase drive letters.
Discovery checks covered multiple depths/candidates, exclusions, root deduplication,
and a junction loop; path-casing checks passed. Live Playnite verification is pending.

Local folder discovery uses the same candidate list with and without an override,
so applying a folder override keeps the game's installation folder in the dropdown.
The Release rebuild passed; live dropdown verification remains pending.

The localization recipes preserve the missing Clear, Configure, OK, Reset, Save,
and Search button labels and the Providers header/tooltip. All 22 referenced
button keys and XAML button content/tooltip localization references resolve in
the English resources. The Release rebuild passed; live rendering remains pending.

View Achievements labels the upstream action `Edit Achievements` and the local-file
action `Edit Local Achievements`. The local action remains visible for Local-provider
games even when file discovery fails, and also appears when a writable local file
is detected. Opening the local editor resets folder discovery before resolving the
file; unsupported or missing files produce an editor message. The Release rebuild
passed; live Playnite verification remains pending.

The Local Automatic folders display also includes each game's Playnite installation
folder and supported subfolders, Documents OnlineFix, ProgramData Steam, and the
Steam installation roots already searched by discovery.

The bundle preserves the English `LOCPlayAch_Button_Remove` resource used by
Local settings, including the custom-folder and excluded-folder Remove buttons.
The fix passed the Release rebuild with no errors and two existing CS0649 warnings.
Live button rendering remains pending.
The refreshed bundle passed a dry run against a clean upstream v4.1.1 checkout,
including patch preflight, 155 overlays, localization, hashes, and protected files.

The bundle also preserves the Overview tab label fix using upstream's existing
`LOCPlayAch_Achievements` resource ("Achievements"). No fork localization key
is added; the obsolete `LOCPlayAch_RecentAchievements` reference is removed.
The refreshed bundle passed a dry run against clean upstream v4.1.1.

The bundle now targets upstream v4.1.1
(`002eaa8b2cdcc5df4c6f4bf2d886c5fbbc2390b2`). The in-place update
retains that commit as the pending merge parent; no commit or push was made.
Steam scanning combines upstream cached-category preservation with the fork's
per-game credentials. Notifications retain upstream progress coalescing and
exception handling alongside custom capture content and selective overlay tracks.
The badge test follows upstream's default/custom color sequence, and the Workshop
package field fixture includes the fork's RetroAchievements subset selection.

The required Release rebuild produced version 4.1.1.1 successfully. The refreshed
bundle passed validation in a clean v4.1.1 checkout, including the three-way patch,
155 overlays, localization recipes, component hashes, and protected-file checks.
The full regression suite passed: 5,027 tests passed, eight skipped, none failed.
Live Playnite verification remains pending.

## Bundle refresh — 2026-10-20

This refresh also preserves the Solaris resource-key collision fix and its
cross-file resource-reference regression test, the Revert button label and
two-way selection bindings, and the detached migration page's name scope.
The Release rebuild, 13 theme discovery/migration tests, and WPF rehosting
binding check passed. Full Revert interaction in Playnite remains pending.
The regenerated bundle passed a dry run in an isolated checkout of the v4.1.0
baseline, including patch preflight, 155 overlays, localization, hashes, and
protected-file checks.

The bundle captures the current working fork against the existing v4.1.0
baseline, including the missing English `LOCPlayAch_Button_Cancel` resource
used by all three Maintenance log selection dialogs. The fix's Release rebuild
passed with no errors and two existing CS0649 warnings. Live dialog verification
remains pending. This refresh does not fetch upstream, commit, or push.
The regenerated bundle passed the dry run in an isolated checkout of that
baseline: three-way patch preflight, 155 overlay files, localization recipes,
component hashes, and protected-file checks.

## v4.1.0 integration — 2026-10-18

The current bundle targets upstream v4.1.0
(`bd9a01d8a87c82ae90c5278ac82f324f227dafff`). The in-place update retains
that commit as the pending merge parent; committing and pushing the reviewed
merge is required before GitHub's behind count changes.

The Release rebuild passed. The regression suite passed 4,997 tests, with eight
skipped and none failing. The PS5 completion-icon regression script also passed.
Live Playnite checks remain necessary for notification rendering, Memories
capture, account switching, and the updated Overview UI.

Export now constructs the shared patch using a temporary index seeded from the
upstream baseline. This preserves upstream-added files during an uncommitted
integration without changing the user's staging. The refreshed bundle is checked
by replaying it into an isolated upstream checkout and comparing project files.

This directory turns the Santodan fork into a repeatable layer over an upstream
PlayniteAchievements checkout. It intentionally does not modify or package:

- `README.md`
- `AddonDBManifest.yaml` (the fork's add-on database identity)
- `source/extension.yaml`
- `InstallerManifest.yaml`

The bundle has three parts:

1. **Overlay files** — files that exist only in the fork. These are copied into
   a new upstream checkout and normally have no merge conflicts.
2. **A three-way Git patch** — only upstream-owned files changed by the fork.
   Full-index blob IDs let Git merge unchanged portions automatically.
3. **Localization recipes** — translation entries are merged by `x:Key`
   instead of by line, avoiding conflicts caused by reordered or reformatted
   resource dictionaries.

Git `rerere` is enabled while applying a bundle, so a conflict resolution Git
has seen before can be reused on later upstream updates.

The behavioral inventory in
[`FORK_FEATURE_CHECKLIST.md`](FORK_FEATURE_CHECKLIST.md) is the post-merge test
checklist for the fork features that have historically been lost during
upstream integrations.

The v4.0.1 recovery status and remaining live checks are recorded in
[`../../UPSTREAM_V4.0.1_CONFLICT_REVIEW.md`](../../UPSTREAM_V4.0.1_CONFLICT_REVIEW.md).
The 2026-10-07 bundle refresh captures the complete current working tree,
including uncommitted fixes; it is not a new upstream fetch, commit, or push.
Implementation coverage does not replace the pending live checks in that review.
This refresh replaces the obsolete cache schema-v19 reconciliation with the
working PS5 Experience Theme Migration/runtime adapter. The migrated theme
enables correction of PS5Core Local trophy progress in memory, including after
refreshes, without changing PS5Core.dll or the achievement database. Theme XAML
contains no dependency on plugin assemblies/resources during startup. The user
confirmed corrected fullscreen percentages on 2026-10-07, including the selected
game's trophy-detail header. That header uses a separate PS5Core selected-game
object. The adapter covers its percentage, earned count and progress bar, as well
as the trophy overlay. PS5Core can omit Provider or populate it with a platform
label such as `PC (Windows)`. Both list and detail progress use trophy counts
consistently rather than gating correction on that unreliable provider label.
The 2026-10-08 refresh also captures synchronization of individual achievement
states and unlock dates from the fork cache by game ID and exact achievement API
name. The adapter refreshes PS5Core filtering/sorting and notifies
`CanSelectUnlocked`/`CanSelectLocked`, so the Unlocked filter becomes selectable
after synchronization. The user confirmed the progress and filter fixes on
2026-10-08. Regression coverage includes actual PS5Core 0.7.4 objects and a live
WPF filter-button binding.
The refresh also captures persistent Theme Migration scrollable/highlight and
per-control choices, the automatic Limited/Full/Custom mode selector, and use of
those saved options for first-time and upgraded themes. Desktop defaults to Full;
Fullscreen retains Limited migration. The 15 targeted regression tests and
Release rebuild passed; live settings-dialog/startup checks remain to be verified.
Automatic theme migration notifications now restart Playnite when clicked, using
Playnite's built-in restart method on the UI thread. The English notification
explains this action. The Release rebuild passed; a live notification-click
restart check remains pending.
Git output and generated JSON/XML/patch reads explicitly use UTF-8, including
under Windows PowerShell 5.1, to preserve non-ASCII text during export/application.
The bundle also captures session unlock tracking to prevent cached achievements
from replaying notifications after a refresh relocks them. Starting-cache unlocks,
silent baseline observations, and announced unlocks remain remembered until the
game stops. Seven targeted tests passed and the Release rebuild succeeded.
The refresh also includes General > Maintenance log actions with file selection
for opening, copying, and deleting logs, theme-aware dialog instructions, and the
localized Cancel button. Opening logs only reports errors. The Release rebuild
passed; live dialog checks are listed in the feature checklist.

The refreshed bundle was dry-run validated against a separate clean checkout of
upstream v4.0.1 (`79108753e3f8ddc775aa569ff8f5ed0362f3f22b`): the three-way
patch, fork-only overlays, localization recipes, hashes, and protected-file
checks passed. This validates replay against that baseline, not conflict-free
application to an as-yet-unseen future upstream release.

## Refresh the bundle from the working fork

Before exporting, update the repository skills so they describe the current code:

1. Review `.agents/skills/santodan-fork-*` (context and its `references/source-map.md`,
   development, maintenance, upstream-update, notifications, local-provider,
   settings-ui, recipes) against the changes being captured. Update file paths,
   symbol names, settings, defaults, removed code and pitfalls they mention.
   A skill that points at a renamed or deleted file costs every later chat tokens.
2. Copy the updated skills to the global skill folder `%USERPROFILE%\.claude\skills\`
   so the outside copies match, and confirm both copies are identical, for example
   `diff -rq .agents/skills/<name> ~/.claude/skills/<name>`.
3. Run the export below. It copies `.agents/skills/` into
   `bundle/overlay/.agents/skills/`, so the copies inside the bundle match too.
   After validation, check that the overlay skill files equal `.agents/skills/`.

Run the export after the fork is working and tested:

```powershell
cd E:\Programs\Playnite\CustomExtension\PlayniteAchievements-main
powershell.exe -NoProfile -ExecutionPolicy Bypass `
    -File .\tools\ForkMaintenance\Export-ForkBundle.ps1 `
    -Baseline upstream/main `
    -Force
```

The export compares the complete working tree (staged and unstaged changes)
with the selected upstream baseline. Fork-only files, shared-file changes, and
localization keys are captured separately. Ignored build output is never
included.

Review the result:

```powershell
git diff -- tools/ForkMaintenance
```

The generated `bundle/bundle.json` records the exact upstream commit and SHA-256
hashes for every generated component.

## Update the current checkout in place

Run the `Update` action from the normal project directory. It fetches upstream,
replaces the tracked non-protected project files with `upstream/main`, and applies
the fork bundle directly in the current checkout:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass `
    -File .\tools\ForkMaintenance\Run-ForkMaintenance.ps1 `
    -Action Update `
    -UpstreamRef upstream/main `
    -NoPause
```

The changes remain uncommitted and appear immediately in the current checkout's
VS Code Source Control panel. The action preserves `README.md`,
`source/extension.yaml`, `InstallerManifest.yaml`, and `tools/ForkMaintenance`.
`AddonDBManifest.yaml` is also protected to retain the fork's update identity.
It refuses to start if other local changes exist, preventing unrelated work from
being overwritten. When upstream is not already an ancestor, the action also
opens a no-content merge before assembling the updated files. After review,
stage and commit normally in VS Code or Git: that commit will have the previous
fork tip and the selected upstream commit as its two parents, so GitHub will not
report the fork as behind those upstream commits. Use `-SkipFetch` only when the
selected upstream ref is already current locally.

If preflight names files the fork patch edits but the checkout lacks, upstream
deleted them: port each fork change to the upstream replacement (or drop it), remove
those sections from the bundle and export again after the update. Overlay partials of
deleted upstream classes must be removed the same way.

Conflict-free does not mean wired: after resolving, compare fork hooks in shared files
whose upstream code was rewritten (event guards, lazy builders) and click through every
Santodan-Fork sub-tab, since a dropped hook fails silently.

If the patch reports conflicts, resolve and stage those files, then resume the
same in-place workflow without resetting the checkout again:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass `
    -File .\tools\ForkMaintenance\Run-ForkMaintenance.ps1 `
    -Action Update `
    -ResumeAfterConflict `
    -NoPause
```

`-ExecutionPolicy Bypass` applies only to that PowerShell process. It does not
change the machine-wide or user-wide execution policy.

The dry run checks:

- patch applicability using Git's three-way merge;
- collisions with fork-only overlay files;
- independent upstream edits to localization keys;
- bundle hashes;
- protected manifests.

The same validation can be invoked through `Test-ForkBundle.ps1`.

If application leaves a real shared-file conflict, resolve it normally. Git
`rerere` records that resolution for later updates. Do not use
`-ForceOverlay` or `-ForceSemantic` until the reported collision has been
reviewed; those switches deliberately choose the fork's version.

## Recommended upstream workflow

1. Run `Run-ForkMaintenance.ps1 -Action Update` in the normal checkout.
2. Resolve only the reported shared-file conflicts, if any.
3. Build and test the extension.
4. Review every change in VS Code.
5. Stage and commit the reviewed update; the pending upstream merge parent is
   retained automatically.
6. Export a fresh bundle against the new upstream baseline.
7. Update the protected manifests manually, outside this tooling.

## Reducing the remaining shared patch

The bundle makes future updates repeatable immediately. Conflicts can be reduced
further over time by moving fork implementations into additive files:

- C# partial classes named `*.Fork.cs`;
- fork-specific services behind small upstream integration hooks;
- separate XAML controls/resource dictionaries;
- one registration table for providers, tabs, and context-menu commands.

After such a refactor, the shared patch should contain mostly small registration
hooks while the implementation remains in conflict-free overlay files.
