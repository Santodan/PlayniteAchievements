<p align="center">
  <picture>
    <source
      media="(prefers-color-scheme: dark)"
      srcset="BrandingPackage/01-logo-dark-backgrounds/pa-stacked-master-crest-wordmark-spaced-gold.png"
    >
    <source
      media="(prefers-color-scheme: light)"
      srcset="BrandingPackage/02-logo-light-backgrounds/pa-stacked-master-crest-wordmark-spaced-blue.png"
    >
    <img
      src="BrandingPackage/01-logo-dark-backgrounds/pa-stacked-master-crest-wordmark-spaced-gold.png"
      alt="Playnite Achievements"
      width="400"
    >
  </picture>
</p>

<h1 align="center">Playnite Achievements - Santodan Fork</h1>

<div align="center">

[![Release](https://img.shields.io/github/v/release/Santodan/PlayniteAchievements?style=for-the-badge&logo=github&color=0ea5e9)](https://github.com/Santodan/PlayniteAchievements/releases/latest)
[![Playnite SDK](https://img.shields.io/badge/Playnite%20SDK-6.14.0-6366f1?style=for-the-badge)](https://playnite.link/)
[![Downloads](https://img.shields.io/github/downloads/Santodan/PlayniteAchievements/total?style=for-the-badge&label=Total%20Downloads&color=10b981)](https://github.com/Santodan/PlayniteAchievements/releases)
[![Latest Release Downloads](https://img.shields.io/github/downloads/Santodan/PlayniteAchievements/latest/total?style=for-the-badge&label=Latest%20Release%20Downloads&color=8b5cf6&cacheSeconds=3600)](https://github.com/Santodan/PlayniteAchievements/releases/latest)
[![\Stars](https://img.shields.io/github/stars/Santodan/PlayniteAchievements?style=for-the-badge&logo=github&label=Stars&color=f59e0b)](https://github.com/Santodan/PlayniteAchievements/stargazers)

</div>

> Official documentation for the base project should be taken from the original repository.
>
> - Original repository: https://github.com/justin-delano/PlayniteAchievements
> - Official wiki / documentation: https://github.com/justin-delano/PlayniteAchievements/wiki
> - Official releases: https://github.com/justin-delano/PlayniteAchievements/releases
> ## Quick Notes For Users Of This Fork
>
>- If you need setup instructions for Steam, GOG, Epic, RetroAchievements, PSN, Xbox, RPCS3, ShadPS4, Xenia, or Exophase, use the upstream wiki first.
>- If you are using this fork specifically for Local support, the main differences are the Local provider, Local overrides, Local compatibility fixes, and Local-focused refresh / notification work listed above.
>
>
> I'm not a developer, I'm a troubleshooting guy, so everything is made with LLM

# What This Fork Focuses On

- Local save support and local achievement
- No need for a steam account to gather the achievements schema
  - There is the option to select between Steam ( API ), SteamHunters and Completionist.me
- Compatibility work for non-standard Steam and local setups
  - If you are using Steam local saves ( GreenLuma or SteamTools, for example) the game will be detected as been from steam, you will need to override the provider to Local
- Per-game Local overrides inside Game Options
- Faster access to saved refresh presets from the main sidebar refresh selector
- Local-only realtime monitoring and notification improvements
- Add all the local achievements' games with the corresponding metadata
- Local Achievement Notification
- `SuccessStory` Import
- Theme and `StartPage` migration

Guides available in [Achievement Notifications Guide](ACHIEVEMENT_NOTIFICATIONS_GUIDE.md) and [Local Provider Troubleshooting](LOCAL_PROVIDER_TROUBLESHOOTING.md)

For KytyPS5, console recompilations, community patches and PC ports, see [Native sources setup and detected files](NATIVE_SOURCES_GUIDE.md).

For idle CPU usage, see [Local polling performance settings](LOCAL_PROVIDER_TROUBLESHOOTING.md#reduce-cpu-usage-while-a-game-is-idle) for recommended settings, explanations of each option, and testing steps.

## Local Provider Folder List And Browse Flow

You can set any custom folder where you have saves located in your system as exception to never detect achievements from it

<img src="Images/LocalAchivementsFolders.png" alt="Sidebar single-game view" width="900">


## Local Game Options Overrides

If you Right-click the game it will show a quicker way to do these changes:

<img src="Images/LocalAchivementsRightClickOptions.png" alt="Sidebar single-game view" width="900">

From the PlayniteAchievements menu inside the game

<img src="Images/LocalAchivementsOverrides.png" alt="Sidebar single-game view" width="900">


## Local Achievements' Games import and `SuccessStory Import`

This is a way of adding all of those achievements that are in the folders ina  way that it isn't needed to go through the folders and adding one by one.

There is also the option to import data from `SuccessStory`. This will go through all the JSON files in the selected SuccessStory folder and import the `Local` games and also the achievements for the games that were detected in them.

<img src="Images/LocalAchivementsGamesImport.png" alt="Sidebar single-game view" width="900">


## Local Achievement Notification

This was a request from a user to have a sound playing when an achievement is unlocked while playing a game.<br>
Extra sounds in the [Resources/AdditionalSounds](source/Resources/AdditionalSounds)<br>
A notification for when the game that is been played has a new achievement unlocked.<br>
You can customize the overlay or use one of the provided themes.<br>
You can enable / disable the `Achievement Notification` in the right click  menu for each game.

<img src="Images/AchievementNotificationMenu.png" alt="Sidebar single-game view" width="900">

<img src="Images/AchievementNotificationTest.png" alt="Sidebar single-game view">


## `StartPage` and Themes compatibility

In the `Theme Migration` tab you will have the possibility to make theme compatible with this fork, and that's also for theme that already support the original PlayniteAchievements fork, they still need to go through the `Theme Migration` since they are point to the other repo and not this one

There is also the `StartPage Compatibility` so the `Local` achievements appear in the `StartPage` extension when `PlayniteAchievements` is selected

<img src="Images/ThemeMigration.png" alt="Sidebar single-game view"  width="900">


# Fork Changelog

The entries below are fork-side changes, grouped by date. When a date includes an upstream sync, only the fork-specific additions are called out here.

## Next release - TBD

- Added a manual update check that the StartPage Enhanced updates button can start
- Added a `Check for update` button in `Santodan-Fork > General`

## 2026-12-30 - v4.3.4.3

- Fixed `Exophase` Cloudflare challenge issue
- Fixed Xbox 360 definition downloads failing silently on a slow dbox.tools (#93)
- Fixed Local overrides and unlocks being lost when a game is removed and added again (#93)
- Fixed Exophase pages being requested repeatedly while Cloudflare blocks them (#93)
- Fixed GameJolt hidden trophies keeping their placeholder icon after unlocking (#93)
- Fixed a disabled RecompLauncher source still being detected and read (#93)
- Fixed manual Exophase refreshes not loading the page during the Cloudflare pause (#93)
- Added `Local` native sources for Zelda: Breath of the Wild (Savage Wind), Super Mario Galaxy (SuperNova1 and Nebula) and Super Mario Galaxy 2 (SuperNova2) (#93)
- Added `Local` support for God of War Collection PC, Killzone 2 (K2XPC) and The Order: 1886 PC ports (#93)
- Added `Local` support for more Grand Theft Auto VI PC runtimes and achievement mods (#93)
- Added `Local` support for SteamFix (FreeTP.Org) saves (#93)
- Fixed older PS3 trophy packages failing to load in `Local` native sources (#93)

## 2026-12-14 - v4.3.4.2

- Fixed the multiple Local save folders notification opening the `Editor` tab in `Manage Achievements` instead of the `Local Saves & Schema`
- Added a deep search for native sources: when the standard paths find no unlock or definition file, the install folder is searched recursively (e.g. Forza Horizon PinyonShift's `source\0.1.1\.local\preview\user\achievements\<TITLEID>.toml`), the found path is remembered and searched again if it moves, and **Inspect files** can detect an Xbox 360 or PS3 recomp this way [#93](https://github.com/Santodan/PlayniteAchievements/issues/93)
- Fixed Local games storing 0 unlocked achievements in their progress row, even when their achievements show as unlocked
- Fixed OnlineFix achievements in Stats.ini not unlocking without the Steam client, and not being notified while playing [#97](https://github.com/Santodan/PlayniteAchievements/issues/97)
- Added the save files to the `Local save folder override` picker, so a single file can be chosen when a folder holds several, and made the file browser show every recognized save file
- Fixed the `Local save folder override` picker and its refresh button staying empty for games without a Steam App ID, even when a save folder was found
- Added native sources from Achievement Watcher Next 3.13: the Prototype ProtoAchievements mod, the Grand Theft Auto VI Meritline mod, the EVAC collection launcher (its PS4 and Xbox 360 games), the Gears of War COGBox collection, and RecompLauncher's own achievements for the ports it installs
- Added XEXRecomp's `hdd\achievements.bin` (Saints Row), GOW3rehooked, Lantern Engine (Bloodborne) and the xlive-steamworks bridge to the Xbox 360, PS4 and Games for Windows - LIVE native sources
- Fixed Forza Horizon ReImagined, the Uncharted ports that dump each game on its own, and PS3 recomp ports that keep their trophy set beside the unlocks or copy it to `dev_hdd0` not finding their achievements
- Fixed a RUNE save that keeps an achievement under two spellings showing it as locked

## 2026-12-04 - v4.3.4.1

- v4.3.4 merge
- Fixed PS3 Recomp unlock files not being found outside gamedata/trophies and tick unlock dates being ignored [#93](https://github.com/Santodan/PlayniteAchievements/issues/93)
- Added Project Dream (Sonic Dream Team) as a Local native source, reading `PCSaveData/achievements.txt` [#93](https://github.com/Santodan/PlayniteAchievements/issues/93)
- Bundled the full Project Dream achievement list (46) with Exophase icons and rarity, so no `achievements-schema.json` is needed [#93](https://github.com/Santodan/PlayniteAchievements/issues/93)
- Native console sources (PS3/PS4/PS5 and Xbox 360 recomps and ports) now take icons and rarity from their Exophase console page by default, instead of every achievement showing as Common [#93](https://github.com/Santodan/PlayniteAchievements/issues/93)
- Added **Local Saves > Refresh from local files (offline)**, which refreshes a Local game from its save and cached definitions without any network request [#93](https://github.com/Santodan/PlayniteAchievements/issues/93)

## Old Changelogs
<details>

## 2026-11-26 - v4.3.3.1

- v4.3.3 merge
- Fixed Local achievement names and descriptions falling back to English from the Steam appcache schema [#96](https://github.com/Santodan/PlayniteAchievements/issues/96)

## 2026-11-24 - v4.3.2.1

- v4.3.2 merge
- Added native emulator, recompilation and PC port achievement support [#93](https://github.com/Santodan/PlayniteAchievements/issues/93)
- Fixed the `Capture delay (ms)` in `Memories` not being applied to the screenshots
- Fixed the `Refresh when game closes` hint pointing to the wrong settings tab
- Removed old unused notification monitors and screenshot code
- Updated the `Achievement Notifications` and `Local Provider Troubleshooting` guides
- Added `Local` support for more emulator save formats (RLD!, ALI213, 3DM, Hoodlum, RAZOR1911, SmartSteamEmu, SKIDROW, CreamAPI), GreenLuma, and GOG, Ubisoft, SocialClub and FINAL FANTASY VII (2013) saves
- Added `Local` progress from `Stats.ini` counters and portable saves named by the game's emulator config files
- Fixed the `SmartSteamEmu`, `SKIDROW` and `CreamAPI` folders being scanned but never read, and the shared `EMPRESS` folder path
- Fixed `LumaPlay` achievements not combining registry unlocks with the full achievement list [#95](https://github.com/Santodan/PlayniteAchievements/issues/95)

## 2026-11-17 - v4.2.1.2

- Fixed Capstone not been generated automatically when the setting was enabled
- Fixed the `Local` provider taking a different ID from the game's description
- Fixed the compatibility with the new `PS5-Experience` v0.9.9
- Fix delayed PS5-Experience achievement progress updates
- Fixed the compatibility with the `Solaris` theme
- Fixed empty theme achievement data caused by missing SQL join
- Fixed missing update notification for new extension's version
- Added a `Offline Cache` in the `Local` platform to use the achievements cache when offline

## 2026-11-07 - v4.2.1.1

- v4.2.1 merge
- Fixed the `Memories` wildcards fetching the incorrect values
- Fixed missing local achievement icons and hidden flags on new Steam Community pages
- Added `Debug` mode in `Santodan-Fork` --> `General`
- Added a `Performance Tab` as a better performance polling mechanism with settings
- Fixed account-free SteamHunters fetching for Local achievements

## 2026-10-25 - v4.1.1.1

- v4.1.1 merge
- Fixed the missing key for the `Cancel` button for the `Logs` buttons
- Fixed the theme migration for `Solaris` theme
- Fixed the missing label for the `Revert` button under the `Theme Migration` tab
- Fixed the `Revert` button not finding any backups to revert under the `Theme Migration` tab
- Fixed blank button labels across `Local` settings, `Local Overrides`, `Custom Schema`, `import dialogs`, and `notification` settings.
- Restored the `Edit Local Achievements` action for `Local` provider games.
- Fixed the installation folder disappearing from the multiple-folders dropdown after applying a folder override.
- Standardized folder and source-path displays to use the casing stored on disk, with uppercase drive letters.
- Added detection for nested `steam_settings` folders beneath the game’s installation directory, including their `settings` and `stats` subfolders. The search respects excluded paths and skips directory links.
- Updated the `Automatic folders` list with missing scan locations and an explanation of nested `steam_settings` detection.
- Restored the upstream themes tabs to the original state
- Moved all the settings related to this fork to the `Santodan-Fork` tab so it is more clear to differentiate the upstream from mine
- Added wildcards to both `Custom Folders` and for `Local Save Folder Override`
- Added wildcards to the `Excluded Folders`
- Changed the entries for my fork related log to be called as `[PlayniteAchievementsPlugin-Santodan]`
- Fixed the progress detecting for achievements with progress
- Added progress related wildcards to the custom notification - `<progress>`, `<progressCurrent>`, `<progressMax>`, and `<progressPercent>`
- Fixed custom schema overrides contaminating the Steam schema cache
- Removed the `Custom Background Image` from the `Achievement Notification` since you can add a `Custom banner image`
- Added a progress bar like option to the `Achievement Notification`
- Redesigned the `Notification Style` tab
- Fixed the `Show Notification` not respecting the `Custom Style`
- Fixed the `Custom Notification` not taking into consideration the settings in the `Notifications` --> `Platforms`
- Fixed `Custom Notification` bypassing platform filters
- Fixed the missing ranks from the `Theme Migration` for the `PS5-Experience`
- Added conditions to the wildcards in the `Custom Notification` under the `Add a condition to a text row` menu under the wildcards
- Added the option to choose between multiple notification or update the current notification for multiple achievements
  - Option present in `Achievement Notifications` --> `General` --> `Use a Single custom notification`
- Added the option to use the upstream notification template instead

## 2026-10-18 - v4.1.0.1

- v4.1.0 merge
- Fixed `PS5-Experience` theme not showing the trophy for 100% games

## 2026-10-14 - v4.0.1.2

- `PS5-Experience` theme now available in the `Theme Migration`
- `Automatically migrate new themes` will respect the selected settings
- Clicking the `New Theme Migrated` popup will restart playnite automatically
- Fixed achievement notification replay after cache relocks and update fork bundle
- Added some log management buttons in the `General`--> `Maintenance` window

## 2026-10-05 - v4.0.1.1

- v4.0.1 merge
- New UI for the `Local Overrides` tab in the `Manage Achievements` to be equal to the `Platform` tab in the `Settings`
- RetroAchievements subnet selector was moved to the `Local Overrides` tab
- `Local` platform separated into tabs for a more user friendly UI ( General / Import / SuccessStory)
- `Custom Folders` and `Excluded Folders` are now presented side by side
- Added an option to respect the achievements cache if the new refresh ahs less achievements than the cache
  - Also added to the `Local Overrides` --> `Local saves & schema` for individual game toggle
- Fixed Local achievement replay and screenshot floods
- Added epic emulator compatibility
- Fixed `SAN` transition screenshot
  - There is now an option in `Memories` to choose the `SAN` view and how many ms before it ends to take the screenshot
- Added a preview of `VIew 1` and `View 2` for `SAN`transitions
  - `Show Vew1` and `Show View2` buttons located under the `Show Notification` in the `Notification Style` menu
- Fix `<rarityIcon>` not taking the achievements points instead of the percentage rarity text
- Fixed the `Show Notification` not hiding on the second click
- Added a on/off background option for primary and secondary icons
- Added a color picker for the primary and secondary icon
- Builder will now populate all the element details under the `Manual Element CSS`
- Fixed the Builder not changing the preview to the correct `Position` when no `SAN` element / transition are present
- Fixed the `Cover` size after changing it size through the builder
- Added a on/off background option for the `Cover` background
- Added a color picker for the `Cover` background
- Added the possibility of attaching icons to the lines
- Corrected the height not changing in the builder with the `Auto height` enabled
- Added a center option for the cover when the `Auto height` is selected
- Added a border-aware text wrapping in both the builder and extension
- Cover element will now appear even when no `Preview Game` is selected
- Added a border size settings
- Added compatibility with `SOVEREIGN.ini`
- Added the installation folder to the Auto-scanned folders' list
- Added the file also to the `Local save folder override` shown path
- Added `<gameUnlockedCount>` and `<gameAchievementCount>` to the notification wildcards
- Added a setting for the extensions to continue to search for the local achievement file when it doesn't exist.
  - It will respect all the default nd custom folders, for all acceptable files
  - The setting for the interval for this check is under `Local` platform in the top of the `Local Achievements Folders and Settings` (default is 5 seconds)

## 2026-09-14 - v3.2.1.1

- v3.2.1 merge
- Made the extension setting to open quicker. It will now load the `Achievement Notification` UI only when entering in it's tab.

## 2026-09-09 - v3.2.0.2

- Fixed not taking the screenshot when achievements were unlocked
- Fixed video recording not working with the custom notification style
- Changed the `[InGameMonitor] Configured...` logs to only when there are changes or every 5 minutes

## 2026-09-09 - v3.2.0.1

- v3.2.0 merge

## 2026-09-06 - v3.1.3.3

- Fixed achievements not been retrieve correctly when an `<appid>.json` existed in the steam's folder
- Fixed freezing when right clicking a game in the library
- Fixed `Solaris` theme migration

## 2026-08-30 - v3.1.3.2

- Fixed missing categorized achievements fro `Local` platform
- Attempt to fix / prevent the `CookiesBadAfterRefresh` in steam refresh

## 2026-08-24 - v3.1.3.1

- v3.1.3 merge

## 2026-08-13 - v3.1.2.1

- v3.1.2 merge
- Fixed steamhunters hidden achievements not respecting the extension language setting
- Fixed the multiple folders dropdown not showing correctly
- Fixed the RA subset selection not been saved after Playnite's restart
- Added the option in the `Theme Migration` to change the right click behavior for the `StartPage` extension to use the default playnite context menu

## 2026-08-08 - v3.1.1.1

- v3.1.1 merge
- Fixed Hidden achievements description not respecting the language setting
- Added the option to apply a selected subset to the RA Game ID Override
- Fixed the achievement refresh to `New Game` when adding a new game to playnite
- Fixed the `clear` in the `Manage Achievements` not clearing the `Provider Override` selection
- Changed the `Inline real-time preview` to show the WebView2 preview instead of the WPF
- Added `Font` to the `Line` customization
- Added `Text formatting` below the `Corners` and `Opacity` settings
- Changed the `Achievement Notification` UI, it now has two tabs:
  - `General`
  - `Notification Style` with all the settings for the custom notification
  - `Memories` with all the settings for the screenshot and the video recording
- Made the `Achievement Notification` screenshot and video recording to work independently if the notification is active or not
  - This way it can be used with the original notification from the original fork with the changes to the settings.
- Changed the Screenshot behavior to be a mirror of the original fork screenshot mechanism with the additional wildcard in the path and name

## 2026-08-06 - v3.1.0.1

- v3.1.0 merge
- Added the setting for the automatic theme migration under the `Theme Migration` tab
- Fixed the friend's achievements not appearing correctly when two friends's accounts are merged
- Added logs for the screenshot and for the video from the `Achievement Notification`
- Removed the always on overlay for the `Achievement Notification`
- Fixed the `<rarity>` wildcard showing the rarity tier instead of percentage.

## 2026-08-02 - v3.0.0.1

- v3.0.0 merge
- `Start-page` migration fixed to not show the friend's achievements
- Added the option for the highlighted achievement in the `Theme Migration`
- Changed the trigger for the `Achievement Notification` to use the one from the original fork
- Changed the screenshot in the `Achievement Notification` to use the one from the original fork but with these custom settings
- Added the video settings to the `Achievement Notification` to use the one from the original fork but with these custom settings
- Change the `Local save folder override` to mention that it isn't using any local folder if that's the case
- Added a refresh icon in the `View Achievements` window to refresh the achievements from that window
- Added a dedicated file for the `Debug` setting for the `Achievement Notification`. The file is called `AchNotifDebug.log`

## 2026-07-27 - v2.5.3.4

- Fixed `RetroAchievements Game ID Override` displaying `No override set` after setting an override
- Removed `Display Order` column since the third click feature sorts with the correct RA order
- Restored the third click in the header to remove the column sort
- Fixed an error in the WebView2 warm-up window
- Fixed an issue where the `Achievement Notification` wasn't trigger any custom setting
- Fixed the first click in the column header is always ascending, the second descending and the third removes the sort
- Added `Opacity` setting for the `Achievement Notification`
- Fixed `Banner opacity` changing the notification opacity
- Fixed the defined overrides not appearing in the `Overview` tab
- Added Debug mode for the achievement notification to generate additional logs
- The setting to have the overlay in the same monitor as the game for multiple monitors is set to false as default

## 2026-07-20 - v2.5.3.3
- Trying to make the WebView notification quicker
- Fixed a duplicate playnite window in the `ALT+TAB` menu in windows
- Removed duplicated variables in the `Achievement Notification`
- Moved `Sound lead` to the sound part
- Removed the limit in the `Sound lead`, it can now accept negative values
- Added notification for `Prestige` and `Collection` level up and tier up
- Added wildcards to the `Save Folder` for the `Achievement Notification` screenshot
- Fixed `Auto resize window to fit text` not working with SAN elements / transitions
- Fixed the screenshot feature nto working with the `API Verification` for `exophase` and `RetroAchievements`
- Fixed the `Remove current slot` size and strange characters
- Fixed the san template remaining active when changed back to the "normal" notifications
- Added `Corners` setting for the icons
- Added `Preview Achievement` next to the `Preview Game`
- Fixed the square shadow when using corners in the notification
- Fixed the screenshot feature taking effect when enabled and the real-time notification been disabled
- Fixed the `Provider Override` not been properly set
- Fixed the `Clear` in the `Manage Achievement` not clearing the `Provider Override`
- Pressing the multiple folders notification will take you to the folder selection page
- Added a setting to have the overlay in the same monitor as the game for multiple monitors
- Fixed the notification not showing the achievement's icon when offline
- Guides added to the github

## 2026-07-09 - v2.5.3.2
- Fixed the multiple folders detection showing the list index instead of the folder path
- Fixed missing `Prestige Score` and `Collection Score` when using `SteamHunters` to fetch the schema
- Fixed `LumaPlay` refreshing without a `LumaPlay.ini` override setting been set
- Fixed the extension trying to fetch achievement for `New Game` when pressing to add a new manual game to the library
- Fixed freeze when `Custom Refresh` checks the authentications
- Fixed missing providers inside the `Overrides` -> `Local` -> `Change Providers`
- Changed the `Real-time monitoring` logs to only be generated every 10 minutes or in case of error
- Fixed some icons missing from schemas from Steam
- Fixed schema fetch not been done through steam when authenticated
- Added support for achievements with a progress bar
- Added the option to refresh the game's achievements when the real time notification is triggered
- Fixed fullscreen themes showing `Unknown` instead of `Local` provider in the achievements
- Added `RetroAchievement` to `Achievement Notification`
 - It might trigger some rate-limit since it is through API
- `Achievement notification` reimagined (`SAN-Integration` branch merged)
  - You can see the changelog in https://github.com/Santodan/PlayniteAchievements/issues/5#issuecomment-4877909986

## 2026-06-22 - v2.5.3.1
- v2.5.2 + v2.5.3 merge
- Fixed the missing `Collection Score`, `Prestige Score` and `Points` columns from the `Game Summary` tab
- Fixed the tooltip when hovering the `Prestige Score` and the `Collection Score` is not been the same as it is in the main fork
- Fixed the main extension page not saving the filters when exiting the page
- Fixed the locked achievements not been greyed out when doing the theme migrations without the scrollable option enabled.
- Fixed the sort for the `Selected Game` in the `Custom (Manual)` menu not saving correctly
- Fixed the stuttering when using the `Game Overview` global hotkey
- Fixed the missing tooltip menu for the `Prestige Score` and the `Collection Score`
- Fixed the wrong placement for the level and points in `Prestige Score` and the `Collection Score`
- Added support for achievement with progress bar


## 2026-06-18 - v2.5.1.1
- v2.5.1 merge
- Fixed `RetroAchievement` sort
- Fixed missing the `DisplayOrder` to confirm the `RetroAchievement` order
- Fixed `Prestige Score` showing wrong values on startup
- Fixed missing tooltip from `Collection Score` and `Prestige Score`
- Fixed the missing right click options in the `Game Summary`
- Fixed the locked achievements have the same icon
- Fixed the Achievements rarity not been filled when there is no achievement file


## 2026-06-16 - v2.5.0.1
- v2.5.0 merge
- Possibility to change to `Manual` from inside the `Overrides`
- Correct string in the `Provider` inside the `Override` menu when set to something different than `Automatic`
- `Manual Tracking` will not appear when a `Provider` has been set besides `Automatic` and `Manual`
- Fix the `Achievement Notification` was not respecting the excluded setting
- The `Collection Score` and `Prestige Score` always appear the bronze and then it refreshes to the actual value
- Fixed the `Refresh this game when it closes` that was not possible to enable per game when the global setting was disabled
- Fixed the wrong notification template appearing when the refresh pool detected more than one achievement

## 2026-06-03 - v2.4.0.1

- v2.4.0 merge
- Fixed the `Manual Tracking` not fetching schemas
- Added the option for a scrollable area in the `Theme Migration` maintaining the original fork option

## 2026-05-31 - v2.3.0.1

- v2.3.0 merge
- Added <rarityIcon> to the `Achievement Notification`
- Added stackable notification like in Steam
- Hopefully, fixed the settings reset issue

## 2026-05-29 - v2.2.0.1

- v2.2.0 merge
- `Custom Schema` always visible
- Fixed `Clear Data` not removing the `Custom Schema`
- Added `Custom Schema` enabled / disabled option
- Added the possibility to create the `Custom Schema` directly form the extension
- Added the option of fetching the icon from `View Achievements` when there is no icon in the `Custom Schema` JSON
- Added the option of setting a `Default` icon in the `Custom Schema`, in the `Icon` tab, that will be set for all the achievements that don't have an icon in the JSON.
- Added more customizations to the `Achievement Notification`
- Added a template builder to create a JSON file that can be imported as the notification template
- Workaround for the reset of the configurations
- `Platform` filter also applies to `All Achievements` tab
- Added support to `TENOKE` achievements
- `Custom Schema` will now take priority over online schema when enabled

## 2026-05-21 - v2.1.5.1

- v2.1.5 merge
- Fixed local `Steam` achievements ( part 99 )
- Added the possibility to have a more than one steam account for achievements
  - It is only possible through API for the additional accounts
- Fixed some `LumaPlay` compatibility bugs
- Fixed `OnlineFix` games wrong achievement detection
- Fixed some missing `Theme Migration` compatibility
- Fixes the duplicated achievements in the `SuccessStory` import
- Added the option to overwriting existing achievements when using the `SuccessStory` import
- Added the possibility to exclude sources when using the `SuccessStory` import
- Added the possibility to edit the achievements through the `View Achievements` view in the game options
- Added the possibility to change the `Local` icon to one of the others platforms
- Added the option to refresh the achievements when the game closes
- Added the option to import custom achievements schemas
- Changed the `Overrides` page to separate this fork's options fromthe main fork
- `Change Provider` added to the `Overrides`
- Added a dropdown in the `Local save folder override` when multiple folders are found
- Fixed the issue of no icons when the achievement file has a broken icon path

## 2026-05-09 - v2.1.3.3

- `LumaPLay` achievements integrated
- Import Local `SuccessStory` achievements history
- Fixed local `Steam` achievements ( Hopefully this is the one )
- Fixed Steam path auto-detect
- Added the option of showing the game's banner and cover in the `Achievement Notification`
- Added exception folders list to the `Local` tab to never get achievements from it

## 2026-05-05 - v2.1.3.2

- Fixed the `Local` achievements not respecting the language setting
  - Added an API token fetch or manual insert for the hidden achievements
- Fixed the extension not clearing the `Steam` authentication
- Added `SteamGridDB` as a icon fetcher for `SteamHunters` and `Completionist` metadata providers
  - If no icon found, will add the cover image as icon
- The `Automatic` metadata fetch will not attempt the correct order:
  - Universal Steam Metadata
  - Steamhunters
  - Completionest.me
  - IGDB
- Add more settings to the overlay notification
- Fixed the `Theme Migration`
- Add `Custom (Manual)` option for the `Default Achievement Sort`
- Add the `Default Achievement Sort` to the main page for a quicker change of sort order
- Sorting by the `Icon` will sort with `RetroAchievement` order
- Added a `StartPage` section in the `Theme Migration` to make it compatibile with the `Local` provider

## 2026-05-01 - v2.1.3.1

- Merge from original v2.1.3 - https://github.com/justin-delano/PlayniteAchievements/releases/tag/v2.1.3
- The default icon will now appear in the `Local` under the `Local provider Icon` when no custom icon was selected
- Corrected some sentence and button sizes in the `Achievement Notification` tab
- Fix the renaming a slot in the `Achievement Notification` custom style not saving
- Fix some settings not been saved in the `Achievement Notification`
- Changed the list of custom style in `Achievement Notification` to only show the saved slots
  - You will have a big list in the dropdown which you can delete and maintain only the one that you want
- Added Exophase to `Achievement Notification`
  - Exophase can apply a rate limit, to be honest, I wouldn't recommend it using it
- Change the default sort on the first click to Descending instead of ascending
  - Text will be A to Z and dates will be newest to latest
- Added the possibility to sort for more than one column by pressing CTRL+MOUSE in the columns
- Added a RetroAchievement like sort
- Correct some UI aligments in the `Local` tab
- Correct an Out Of Memory error when saving the settings
- Added a setting to stop receiving the notificaitons when is detected more than one save location for the game
- Remove the notification for the upstream fork updates
- Fixed the compatibility with the new Aniki-Remake theme
- Fixed the compatibility with the new Solaris theme
- Fixed the compatibility with the Toggle theme
- Fixed the compatibility with the PS5Reborn theme
- Updated the `Theme Migration` for theme that are pointing for the original fork
- In the `Theme Migration` no more need to revert and apply again the same theme, it will now do that when applying it to a theme that was already migrated

## 2026-04-22 - v2.1.2.2

- Fixed the local steam achievements not having rarity
- Added the option to change the steam user for local steam achivements detection
- Added the option to do take a screenshot when a new achievemnt is unlocked with the `Real-time Local unlock checks`
- Moved `Real-time Local unlock checks` settings to its own setting tab called `Achievements Notification`
- Changed the sound notification settings for the achievement notification
- Added a windows notification for new achievements when using the `Achievement Notification`, this can be a Overlay or Windows notification
  - The overlay notification is fully customizable
- Added the option to disable the `Achivement Notification` for that specific game
- The grid's column width will now maintain their size when moving out and then in the extension's page
- Added a setting in the `Display` tab to have the text in the grid as wrap
- Added an `All Achievements` tab
- Correct the Steam game import importing DLCs to the library addiitonally to the main game
- Changed the method to import steam games to be quicker ( I recommend to use the integrated Playnite Steam extension to get the games )
- Stop detecting all the achievements with the description `Local achievement from Local`

## 2026-04-21 - v2.1.2.1

- Merge from original v2.1.2 - https://github.com/justin-delano/PlayniteAchievements/releases/tag/v2.1.2
- Corrected the compatability with Anaki themes
- Corrected the steam import without API key
- Added the possibility to import Steam family-shared games and achievements
- Corrected the steam import not going through the Universal Steam Metadata when selected
- Added an icon for the `Local` provider and a way of changing to your own icon
- Import achievements metadata even when there is no achievements file locally
- Added a list of target games in the custom refresh
- Added Steam Family Sharing as a separate entry in the custom refresh platform list
- `Local` in the Custom refresh menu will only show games that aren't part of the other selectabled options in the list

### 2026-04-17 - v2.1.1.3

- Added anonymous Steam metadata lookup for the Local provider without requiring Steam API access, including selectable SteamHunters and Completionist.me source priority in Local settings.
- Changed the Steam-mode anonymous fallback flow to prefer SteamHunters first, with Steam Community kept only as a later title-based fallback and old Community-first configs remapped away from that path.
- Improved Local schema matching, hidden-achievement handling, and metadata enrichment for anonymous Steam sources so titles, descriptions, icons, and hidden flags resolve more reliably when public data is available.
- Fixed Local schema fallback order so progress-only Goldberg or GSE `achievements.json` files are no longer mistaken for full schema payloads.
- Removed the need for the steam account to have an API key
- Better refresh performance
- No longer needed the Steam API key for the extension to gather the owned games
- Added setting in the General tab to select the default filter in the main page
- Added the option to import all local games with achievements to the library and get the metadata ( Tested with Steam universal Metadata extension )
- Fixed theme migration

### 2026-04-15 - v2.1.1.2

- Updated the fork release metadata to `v2.1.1.2` so Playnite can notify users about new Santodan fork releases.
- Preserved the fork-specific addon identity so upstream releases no longer appear as direct Playnite extension updates for this fork.
- Fixed a merged dependency regression by restoring the working `protobuf-net 2.4.8` references used by the fork build.
- Fixed custom refresh UI freezes by moving expensive target-estimation work off the UI thread.

### 2026-04-15

- Synced the fork forward to the upstream `v2.1.0` codebase.
- Added near-real-time Local achievement monitoring for the currently running game only, instead of polling the whole library.
- Added Local unlock notifications with sound playback.
- Added bundled Local notification sounds plus a separate custom sound-path override.
- Added a Local test notification action so the configured notification + sound can be tested from settings.
- Set the Local default bundled sound flow to use a bundled fallback instead of requiring a custom path.
- Added quick access to saved custom refresh presets from the main sidebar refresh selector.
- Changed the sidebar refresh selector so presets are grouped under a `Presets` menu entry instead of being mixed into the top-level refresh list.
- Fixed Local-only preset targeting and estimation so Local presets only count games that the Local provider can actually resolve.
- Improved extra custom local-save-folder handling so it works as a list with browse support instead of a single raw path.

### 2026-04-11

- Fixed Local save handling for RUNE and OnlineFix layouts.

### 2026-04-08

- Changed Local behavior so cached Local achievement data is preserved when Steam API access is unavailable instead of trying to refetch everything and losing useful local-state visibility.

### 2026-04-07

- Added GreenLuma / SteamTool compatibility improvements.

### 2026-04-06

- Added per-game Local Steam App ID overrides in Game Options.
- Added per-game Local folder overrides in Game Options.

### 2026-04-01

- Added compatibility with the StartPage extension.
- Updated post-build handling to improve `Toolbox.exe` detection and execution.
- Synced the fork state around the upstream `v2.0.2` release.

### 2026-03-31

- Updated the fork for the upstream `2.0.0` / `2.0.1` transition.
- Renamed and reshaped the old cracked-save workflow into the Local provider flow.
- Added support for showing locked achievements even when `achievements.json` does not exist, as long as Local schema / cache data can still resolve them.
- Updated local extension naming and IDs for the fork.
- Replaced `CrackedSavesProvider` with `LocalSavesProvider`.

### 2026-03-29

- Added initial support for Local saves.
- Cleaned up leftover provider debug-path behavior during the early Local provider work.

</details>

## Upstream Docs And Credits

- Upstream project: https://github.com/justin-delano/PlayniteAchievements
- Upstream documentation: https://github.com/justin-delano/PlayniteAchievements/wiki
- Upstream releases: https://github.com/justin-delano/PlayniteAchievements/releases
- Santodan fork: https://github.com/Santodan/PlayniteAchievements
