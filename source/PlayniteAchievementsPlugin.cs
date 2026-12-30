using ForkLog = PlayniteAchievements.Services.Logging.ForkLogger;
using System;
using System.Collections.Generic;
using PlayniteAchievements.Providers.Local;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows;
using PlayniteAchievements.Models;
using PlayniteAchievements.Models.Settings;
using PlayniteAchievements.Models.Tagging;
using PlayniteAchievements.Models.ThemeIntegration;
using PlayniteAchievements.Models.Achievements;
using PlayniteAchievements.Services.Achievements;
using PlayniteAchievements.Services.Cache;
using PlayniteAchievements.Services.GameCustomData;
using PlayniteAchievements.Services.Refresh;
using PlayniteAchievements.ViewModels;
using PlayniteAchievements.Providers;
using PlayniteAchievements.Services;
using PlayniteAchievements.Providers.Manual;
using PlayniteAchievements.ViewModels.ManageAchievements;
using PlayniteAchievements.Views;
using PlayniteAchievements.Views.Helpers;
using Playnite.SDK;
using Playnite.SDK.Events;
using Playnite.SDK.Models;
using Playnite.SDK.Plugins;
using PlayniteAchievements.Common;
using PlayniteAchievements.Services.Images;
using PlayniteAchievements.Services.Logging;
using PlayniteAchievements.Services.Notifications;
using PlayniteAchievements.Services.Showcase;
using PlayniteAchievements.Services.Summaries;
using PlayniteAchievements.Services.Library;
using PlayniteAchievements.Services.Friends;
using PlayniteAchievements.Services.ThemeIntegration;
using PlayniteAchievements.Services.ThemeMigration;
using PlayniteAchievements.Services.Tagging;
using PlayniteAchievements.Services.Rules;
using PlayniteAchievements.Services.UI;
using PlayniteAchievements.Providers.Steam;
using System.Threading.Tasks;
using System.Threading;
using System.Windows.Shell;
using System.Windows.Threading;
using LiveCharts;
using LiveCharts.Configurations;
using LiveCharts.Wpf;
using PlayniteAchievements.Services.UI.Controller;

namespace PlayniteAchievements
{
    public partial class PlayniteAchievementsPlugin : GenericPlugin
    {
        private readonly ILogger _logger;


        // Set Properties before constructor runs
        private static readonly GenericPluginProperties _pluginProperties = new GenericPluginProperties
        {
            HasSettings = true
        };

        private static readonly string[] ProviderDisplayOrder =
        {
            "Steam", "Local", "Epic", "GOG", "BattleNet", "EA", "Ubisoft", "GameJolt", "Riot", "PSN", "Xbox", "Meta", "GooglePlay", "Apple", "FFXIV", "Minecraft", "RetroAchievements", "RPCS3", "ShadPS4", "Vita3K", "Xenia", "Manual", "Exophase", "Hoyoverse"
        };

        private static readonly string[] ProviderRefreshOrder =
        {
            "Manual", "FFXIV", "Exophase", "Steam", "Epic", "GOG", "BattleNet", "EA", "Ubisoft", "GameJolt", "Riot", "GW2", "Hypixel", "Meta", "Hoyoverse", "RPCS3", "ShadPS4", "Vita3K", "PSN", "Xenia", "Xbox", "Minecraft", "RetroAchievements"
        };

        private readonly PlayniteAchievementsSettingsViewModel _settingsViewModel;
        private readonly RefreshRuntime _refreshService;
        private readonly AchievementOverridesService _achievementOverridesService;
        private readonly AchievementMarkerToggle _achievementMarkerToggle;
        private readonly AchievementDataService _achievementDataService;
        private readonly Services.LinkedFiles.LinkedFileSchemaStore _linkedFileSchemaStore;
        private Services.LinkedFiles.LinkedFileSyncService _linkedFileSyncService;
        private readonly ICacheManager _cacheManager;
        private readonly IFriendCacheManager _friendCacheManager;
        private readonly MemoryImageService _imageService;
        private readonly DiskImageService _diskImageService;
        private readonly RayTrackService _rayTrackService;
        private readonly ManagedCustomIconService _managedCustomIconService;
        private readonly NotificationImageStore _notificationImageStore;
        private readonly FallbackIconStore _fallbackIconStore;
        private readonly ShowcaseImageStore _showcaseImageStore;
        private readonly Services.Metadata.MetadataLinkStore _metadataLinkStore;
        private readonly Services.Metadata.MetadataStateStore _metadataState;
        private NotificationStylePortableStore _notificationStylePortableStore;
        private NotificationStylePresetStore _notificationStylePresetStore;
        private Services.Workshop.PackagePresetStore _colorPresetStore;
        private Services.Workshop.PackagePresetStore _unlockSoundPresetStore;
        private Services.Sound.UnlockSoundPortableStore _unlockSoundPortableStore;
        private Services.Workshop.BundlePortableStore _bundlePortableStore;
        private Services.Workshop.ColorPackPortableStore _colorPackPortableStore;
        private Services.Workshop.WorkshopIdentityStore _workshopIdentityStore;
        private Services.Library.LibraryStore _libraryStore;
        private Services.Library.LibraryApplyService _libraryApplyService;
        private Services.Library.ColorsLibraryAdapter _colorsLibraryAdapter;
        private Services.Library.SoundsLibraryAdapter _soundsLibraryAdapter;
        private Services.Library.NotificationLibraryTargets _notificationLibraryTargets;
        private Services.Library.SoundsLibraryTargets _soundsLibraryTargets;
        private Services.Library.ShowcaseLibraryTargets _showcaseLibraryTargets;
        private Services.Library.GameLinkStore _gameLinkStore;
        private Services.Library.GameDataLinkService _gameDataLinks;
        private Services.Library.LibraryUpdateService _libraryUpdateService;
        private int _droppedLibraryItemsQueued;
        private Services.Workshop.WorkshopInstaller _workshopInstaller;
        private Services.Workshop.WorkshopClient _workshopClient;
        private Services.Workshop.WorkshopSubmissionClient _workshopSubmissionClient;
        private Services.Workshop.WorkshopStatsClient _workshopStatsClient;
        private Services.Workshop.WorkshopStatsStore _workshopStatsStore;
        private Services.Workshop.WorkshopShareService _workshopShareService;
        private readonly NotificationPublisher _notifications;
        private readonly Services.ReleaseMonitoring.ForkReleaseMonitor _forkReleaseMonitor;
        private readonly ProviderRegistry _providerRegistry;
        private readonly GameCustomDataStore _gameCustomDataStore;
        private readonly Services.CustomProviders.CustomProviderStore _customProviderStore;
        private readonly ManualSourceRegistry _manualSourceRegistry;
        private readonly SubscriptionCollection _eventSubscriptions = new SubscriptionCollection();

        /// <summary>The achievement pins as last seen.</summary>
        private HashSet<string> _achievementPinKeys = new HashSet<string>();

        private readonly BackgroundUpdater _backgroundUpdates;
        private Services.Workshop.WorkshopUpdateChecker _workshopUpdateChecker;
        private readonly InGameAchievementMonitor _inGameMonitor;
        private readonly ActiveGameWindowTracker _windowTracker;
        private readonly Services.Sound.UnlockSoundService _unlockSounds;
        private readonly ToastNotificationService _toastNotifications;
        private readonly Services.Recording.UnlockRecordingService _unlockRecordings;
        private readonly Services.Captures.CaptureLibraryService _captureLibraryService;
        private Services.Captures.CaptureIndexSync _captureIndexSync;

        /// <summary>
        /// Started process ids of currently running games (from OnGameStarted), used to identify
        /// each game's window/monitor for unlock screenshots and recordings. Order tracks most
        /// recently started first. Guarded by <see cref="_runningGamesLock"/>.
        /// </summary>
        private readonly object _runningGamesLock = new object();
        private readonly List<Guid> _runningGameOrder = new List<Guid>();
        private readonly Dictionary<Guid, int?> _startedProcessIds = new Dictionary<Guid, int?>();
        private readonly RefreshEntryPoint _refreshCoordinator;
        private bool _applicationStarted;
        private int _suspendNewGameAutoRefreshCount;
        private readonly object _newGameAutoRefreshSync = new object();
        private readonly HashSet<Guid> _deferredNewGameRefreshIds = new HashSet<Guid>();

        // Top panel item
        private PlayniteAchievementsTopPanelItem _topPanelItem;

        // Theme integration
        private readonly FullscreenWindowService _fullscreenWindowService;
        private readonly ThemeIntegrationService _themeIntegrationService;
        private readonly ThemeControlRegistry _themeControlRegistry;
        private readonly AchievementResourceService _resourceService;
        private readonly PluginWindowService _windowService;
        private readonly AchievementHotkeyTargetResolver _achievementHotkeyTargetResolver;
        private readonly AchievementHotkeyService _achievementHotkeyService;
        private readonly FullscreenControllerNavigationService _fullscreenControllerNavigationService;
        private readonly ThemeAutoMigrationService _themeAutoMigrationService;

        // Tagging
        private readonly object _tagSyncGate = new object();
        private readonly HashSet<Guid> _pendingTagSyncIds = new HashSet<Guid>();

        /// <summary>
        /// Games whose change can only have moved the Customized tag, so they are reconciled
        /// without the achievement load a full evaluation does.
        /// </summary>
        private readonly HashSet<Guid> _pendingCustomizationTagSyncIds = new HashSet<Guid>();
        private bool _tagSyncDrainRunning;
        private TagSyncService _tagSyncService;
        private FilterExclusionRuleService _filterExclusionRules;

        internal FilterExclusionRuleService FilterExclusionRules => _filterExclusionRules;
        private AutoCapstoneMaintainer _autoCapstoneMaintainer;
        private AutoCapstoneGenerator _autoCapstoneGenerator;
        private AutoCapstoneAuthoring _autoCapstoneAuthoring;
        private AutoCapstoneTextService _autoCapstoneTextService;

        /// <summary>
        /// Games added to the library but not yet refreshed. Held until OnLibraryUpdated so the
        /// refresh (and its tag and feature sync write) lands after Playnite's post-import metadata
        /// download; a Tags or Features field already holding a managed item makes that download
        /// skip the field.
        /// </summary>
        private readonly object _pendingNewGamesGate = new object();
        private readonly HashSet<Guid> _pendingNewGameIds = new HashSet<Guid>();

        public override Guid Id { get; } =
            Guid.Parse("e6aad2c9-6e06-4d8d-ac55-ac3b252b5f7b");

        public PlayniteAchievementsSettings Settings => _settingsViewModel.Settings;
        public ProviderRegistry ProviderRegistry => _providerRegistry;
        internal ManualSourceRegistry ManualSources => _manualSourceRegistry;

        /// <summary>
        /// Installed themes as scanned once per session, shared by theme auto-migration, the
        /// Themes settings tab and first-time setup.
        /// </summary>
        internal ThemeDiscoveryCache DiscoveredThemes { get; private set; }

        /// <summary>Per-game links to metadata sources, edited on the Manage Achievements Overview.</summary>
        public Services.Metadata.MetadataLinkStore MetadataLinks => _metadataLinkStore;

        /// <summary>
        /// True while a settings window holds a pending edit snapshot. Editors that write straight
        /// to the live persisted tree suppress their own save while this is true, leaving the
        /// settings window's OK/Cancel to decide.
        /// </summary>
        public bool IsSettingsEditSessionActive => _settingsViewModel?.IsEditSessionActive ?? false;

        /// <summary>The unlock sound service, for the settings page's per-tier table and Test buttons.</summary>
        internal Services.Sound.UnlockSoundService UnlockSounds => _unlockSounds;
        public GameCustomDataStore GameCustomDataStore => _gameCustomDataStore;
        public Services.CustomProviders.CustomProviderStore CustomProviderStore => _customProviderStore;
        public IReadOnlyList<IDataProvider> Providers => _refreshService?.Providers;
        public RefreshRuntime RefreshRuntime => _refreshService;
        public AchievementOverridesService AchievementOverridesService => _achievementOverridesService;
        public AutoCapstoneMaintainer AutoCapstoneMaintainer => _autoCapstoneMaintainer;
        public AutoCapstoneAuthoring AutoCapstoneAuthoring => _autoCapstoneAuthoring;
        public AchievementMarkerToggle AchievementMarkerToggle => _achievementMarkerToggle;
        public AchievementDataService AchievementDataService => _achievementDataService;
        public Services.LinkedFiles.LinkedFileSchemaStore LinkedFileSchemaStore => _linkedFileSchemaStore;
        public Services.LinkedFiles.LinkedFileSyncService LinkedFileSyncService => _linkedFileSyncService;
        public MemoryImageService ImageService => _imageService;
        public DiskImageService DiskImageService => _diskImageService;
        public RayTrackService RayTrackService => _rayTrackService;
        internal Services.Captures.CaptureLibraryService CaptureLibraryService => _captureLibraryService;
        public ManagedCustomIconService ManagedCustomIconService => _managedCustomIconService;
        public ICacheManager CacheManager => _cacheManager;
        public NotificationImageStore NotificationImageStore => _notificationImageStore;
        public FallbackIconStore FallbackIconStore => _fallbackIconStore;
        public ShowcaseImageStore ShowcaseImageStore => _showcaseImageStore;
        public NotificationStylePortableStore NotificationStylePortableStore =>
            _notificationStylePortableStore ?? (_notificationStylePortableStore =
                new NotificationStylePortableStore());
        public NotificationStylePresetStore NotificationStylePresetStore =>
            _notificationStylePresetStore ?? (_notificationStylePresetStore =
                new NotificationStylePresetStore(NotificationStylePortableStore, GetPluginUserDataPath()));
        public Services.Sound.UnlockSoundPortableStore UnlockSoundPortableStore =>
            _unlockSoundPortableStore ?? (_unlockSoundPortableStore =
                new Services.Sound.UnlockSoundPortableStore(GetPluginUserDataPath(), _logger));
        public Services.Workshop.ColorPackPortableStore ColorPackPortableStore =>
            _colorPackPortableStore ?? (_colorPackPortableStore = new Services.Workshop.ColorPackPortableStore());
        /// <summary>Saved color sets (.pacolors files), the presets behind Display > Colors.</summary>
        public Services.Workshop.PackagePresetStore ColorPresetStore =>
            _colorPresetStore ?? (_colorPresetStore = new Services.Workshop.PackagePresetStore(
                GetPluginUserDataPath(),
                Services.Library.LibraryStore.FolderOf(Services.Library.LibraryItemKind.Colors),
                Services.Workshop.ColorPackPortableStore.PackageFileExtension,
                path => ColorPackPortableStore.Read(path)));
        /// <summary>Saved sound packs (.pasounds files), the presets behind the unlock sounds card.</summary>
        public Services.Workshop.PackagePresetStore UnlockSoundPresetStore =>
            _unlockSoundPresetStore ?? (_unlockSoundPresetStore = new Services.Workshop.PackagePresetStore(
                GetPluginUserDataPath(),
                Services.Library.LibraryStore.FolderOf(Services.Library.LibraryItemKind.Sounds),
                Services.Sound.UnlockSoundPortableStore.PackageFileExtension,
                path => UnlockSoundPortableStore.Inspect(path)));
        public Services.Workshop.BundlePortableStore BundlePortableStore =>
            _bundlePortableStore ?? (_bundlePortableStore =
                new Services.Workshop.BundlePortableStore(NotificationStylePortableStore, UnlockSoundPortableStore, ColorPackPortableStore, _logger));
        public Services.Workshop.WorkshopIdentityStore WorkshopIdentityStore =>
            _workshopIdentityStore ?? (_workshopIdentityStore =
                new Services.Workshop.WorkshopIdentityStore(GetPluginUserDataPath(), _logger));
        /// <summary>The library index over the preset folders (UserData\library\library.json).</summary>
        public Services.Library.LibraryStore LibraryStore
        {
            get
            {
                if (_libraryStore == null)
                {
                    _libraryStore = new Services.Library.LibraryStore(
                        GetPluginUserDataPath(),
                        (ex, message) => _logger?.Warn(ex, message));
                    _libraryStore.Changed += LibraryStore_Changed;
                }

                return _libraryStore;
            }
        }

        /// <summary>The links of per-game targets (UserData\library\links.json).</summary>
        public Services.Library.GameLinkStore GameLinkStore =>
            _gameLinkStore ?? (_gameLinkStore = new Services.Library.GameLinkStore(
                LibraryStore.LibraryDirectory,
                (ex, message) => _logger?.Warn(ex, message)));

        /// <summary>Each game's Workshop game data record: its link, package copy and baseline.</summary>
        public Services.Library.GameDataLinkService GameDataLinks =>
            _gameDataLinks ?? (_gameDataLinks = new Services.Library.GameDataLinkService(
                GameLinkStore,
                LibraryStore.LibraryDirectory,
                System.IO.Path.Combine(GetPluginUserDataPath(), Services.Library.LibraryStore.GameDataBaselinesFolder),
                gameId => GameCustomDataStore != null && GameCustomDataStore.TryLoad(gameId, out var data) ? data : null,
                gameId => ManagedCustomIconService?.GetGameCustomIconDirectory(gameId.ToString("D")),
                (ex, message) => _logger?.Warn(ex, message)));

        /// <summary>Writes Workshop packages into the library and keeps the targets that follow library items in step.</summary>
        public Services.Library.LibraryUpdateService LibraryUpdateService =>
            _libraryUpdateService ?? (_libraryUpdateService = new Services.Library.LibraryUpdateService(
                LibraryApplyService,
                GameLinkStore,
                new Services.Library.ISettingsLibraryAdapter[] { ColorsLibraryAdapter, SoundsLibraryAdapter },
                () => _settingsViewModel?.Settings?.Persisted,
                update => ApplyLibrarySettingsChange(update, includeEditSnapshot: true),
                update => ApplyLibrarySettingsChange(update, includeEditSnapshot: false),
                new Services.Library.ILibraryTargetResolver[] { NotificationLibraryTargets, SoundsLibraryTargets, ShowcaseLibraryTargets }));
        /// <summary>Applies library items to their targets and keeps the links and baselines.</summary>
        public Services.Library.LibraryApplyService LibraryApplyService =>
            _libraryApplyService ?? (_libraryApplyService = new Services.Library.LibraryApplyService(
                LibraryStore,
                new Services.Library.LibraryBaselineStore(
                    LibraryStore.LibraryDirectory,
                    (ex, message) => _logger?.Warn(ex, message))));
        /// <summary>The colors target (Display > Colors) as a library adapter.</summary>
        public Services.Library.ColorsLibraryAdapter ColorsLibraryAdapter =>
            _colorsLibraryAdapter ?? (_colorsLibraryAdapter = new Services.Library.ColorsLibraryAdapter(ColorPackPortableStore));
        /// <summary>
        /// The unlock sounds target as a library adapter. Its prunes keep every pack's files: the
        /// global and platform packs of the live settings and of the edit snapshot, so a Cancel
        /// restores sounds that still exist, and every game's own pack.
        /// </summary>
        public Services.Library.SoundsLibraryAdapter SoundsLibraryAdapter =>
            _soundsLibraryAdapter ?? (_soundsLibraryAdapter = new Services.Library.SoundsLibraryAdapter(
                UnlockSoundPortableStore,
                ReferencedUnlockSoundPacks));

        /// <summary>The platform and game sound scopes as library targets.</summary>
        public Services.Library.SoundsLibraryTargets SoundsLibraryTargets =>
            _soundsLibraryTargets ?? (_soundsLibraryTargets = new Services.Library.SoundsLibraryTargets(
                SoundsLibraryAdapter,
                () => _gameCustomDataStore,
                () => _settingsViewModel?.Settings?.Persisted,
                gameId => _achievementDataService?.GetGameHeader(gameId)?.EffectiveProviderKey));

        private IEnumerable<UnlockSoundSettings> ReferencedUnlockSoundPacks()
        {
            var packs = new List<UnlockSoundSettings>();
            foreach (var persisted in new[] { _settingsViewModel?.Settings?.Persisted, _settingsViewModel?.EditSnapshotPersisted })
            {
                if (persisted == null)
                {
                    continue;
                }

                packs.Add(persisted.UnlockSounds);
                packs.AddRange(persisted.ProviderUnlockSounds.Values);
            }

            var store = _gameCustomDataStore;
            if (store != null)
            {
                packs.AddRange(store.QueryAll(all => all
                    .Select(data => data?.UnlockSounds)
                    .Where(sounds => sounds != null)
                    .ToList()));
            }

            return packs;
        }

        /// <summary>
        /// The notification and frame scopes (global, platform, game) as library targets. Their
        /// slot images are pruned against the live settings, the edit snapshot and every game.
        /// </summary>
        public Services.Library.NotificationLibraryTargets NotificationLibraryTargets
        {
            get
            {
                if (_notificationLibraryTargets == null)
                {
                    var templates = new Services.Library.ResolverTemplateFiles(new AchievementToastTemplateResolver(
                        PlayniteApi,
                        _logger,
                        customTemplatesDirectory: AchievementToastTemplateResolver.GetCustomTemplatesDirectory(GetPluginUserDataPath())));
                    Services.Library.NotificationStyleLibraryAdapter Adapter(bool isFrame) =>
                        new Services.Library.NotificationStyleLibraryAdapter(
                            isFrame,
                            NotificationStylePortableStore,
                            _notificationImageStore,
                            templates,
                            PruneNotificationImages,
                            (ex, message) => _logger?.Warn(ex, message));
                    _notificationLibraryTargets = new Services.Library.NotificationLibraryTargets(
                        Adapter(isFrame: false),
                        Adapter(isFrame: true),
                        () => _gameCustomDataStore,
                        () => _settingsViewModel?.Settings?.Persisted,
                        gameId => _achievementDataService?.GetGameHeader(gameId)?.EffectiveProviderKey);
                }

                return _notificationLibraryTargets;
            }
        }

        /// <summary>The showcase pages as library targets.</summary>
        public Services.Library.ShowcaseLibraryTargets ShowcaseLibraryTargets =>
            _showcaseLibraryTargets ?? (_showcaseLibraryTargets = new Services.Library.ShowcaseLibraryTargets(
                () => _settingsViewModel?.Settings?.Persisted,
                path => _showcaseImageStore?.Import(path),
                AfterShowcaseLibraryWrite));

        /// <summary>
        /// After a library item changed a page of the live layout: unused profile images go
        /// (only outside a settings edit session, whose snapshot may still show them) and the
        /// open showcase redraws.
        /// </summary>
        private void AfterShowcaseLibraryWrite(PersistedSettings settings)
        {
            if (settings == null || !ReferenceEquals(settings, _settingsViewModel?.Settings?.Persisted))
            {
                return;
            }

            if (_settingsViewModel?.IsEditSessionActive != true)
            {
                _showcaseImageStore?.Prune(settings.Showcase);
            }

            Services.Showcase.ShowcaseConfigurationEvents.RaiseChanged();
        }

        /// <summary>Removes notification slot images that neither the live settings, the edit snapshot nor any game refers to.</summary>
        private void PruneNotificationImages()
        {
            _notificationImageStore?.PruneOrphans(
                new[] { _settingsViewModel?.Settings?.Persisted, _settingsViewModel?.EditSnapshotPersisted },
                _gameCustomDataStore?.LoadAll());
        }

        /// <summary>
        /// Applies <paramref name="update"/> to the live settings and, while the settings window
        /// is open, to its edit snapshot, for changes that must survive a Cancel (a preset file
        /// deleted, a library update merged from outside the settings).
        /// </summary>
        public void UpdateSettingsIncludingEditSnapshot(Action<PersistedSettings> update)
        {
            _settingsViewModel?.UpdatePersistedIncludingEditSnapshot(update);
        }

        /// <summary>
        /// Applies a library change to the live settings (and the edit snapshot when
        /// <paramref name="includeEditSnapshot"/>), and saves the settings when no settings window
        /// is open to save them on OK.
        /// </summary>
        private void ApplyLibrarySettingsChange(Action<PersistedSettings> update, bool includeEditSnapshot)
        {
            if (update == null || _settingsViewModel?.Settings?.Persisted == null)
            {
                return;
            }

            if (includeEditSnapshot)
            {
                UpdateSettingsIncludingEditSnapshot(update);
            }
            else
            {
                update(_settingsViewModel.Settings.Persisted);
            }

            if (!_settingsViewModel.IsEditSessionActive)
            {
                PersistSettingsForUi();
            }
        }

        /// <summary>
        /// A reconcile may have dropped items whose files are gone; their links end once the UI
        /// thread is free. Repeated changes coalesce into one pass.
        /// </summary>
        private void LibraryStore_Changed(object sender, EventArgs e)
        {
            var dispatcher = PlayniteApi?.MainView?.UIDispatcher ?? System.Windows.Application.Current?.Dispatcher;
            if (dispatcher == null || System.Threading.Interlocked.Exchange(ref _droppedLibraryItemsQueued, 1) == 1)
            {
                return;
            }

            dispatcher.BeginInvoke(new Action(() =>
            {
                System.Threading.Interlocked.Exchange(ref _droppedLibraryItemsQueued, 0);
                try
                {
                    var dropped = LibraryUpdateService.UnlinkDropped();
                    if (dropped > 0)
                    {
                        _logger?.Info($"[Library] Ended the links to {dropped} item(s) whose files are gone.");
                    }
                }
                catch (Exception ex)
                {
                    _logger?.Warn(ex, "Failed ending the links to dropped library items.");
                }
            }), System.Windows.Threading.DispatcherPriority.Background);
        }

        public Services.Workshop.WorkshopInstaller WorkshopInstaller =>
            _workshopInstaller ?? (_workshopInstaller =
                new Services.Workshop.WorkshopInstaller(this, WorkshopIdentityStore, _logger));
        public Services.Workshop.WorkshopClient WorkshopClient =>
            _workshopClient ?? (_workshopClient = new Services.Workshop.WorkshopClient(
                null,
                System.IO.Path.Combine(GetPluginUserDataPath(), Services.Workshop.WorkshopIdentityStore.DirectoryName, "cache"),
                _logger));
        public Services.Workshop.WorkshopSubmissionClient WorkshopSubmissionClient =>
            _workshopSubmissionClient ?? (_workshopSubmissionClient = new Services.Workshop.WorkshopSubmissionClient(null));
        public Services.Workshop.WorkshopStatsClient WorkshopStatsClient =>
            _workshopStatsClient ?? (_workshopStatsClient = new Services.Workshop.WorkshopStatsClient(null, _logger));
        public Services.Workshop.WorkshopStatsStore WorkshopStatsStore =>
            _workshopStatsStore ?? (_workshopStatsStore =
                new Services.Workshop.WorkshopStatsStore(WorkshopStatsClient, WorkshopIdentityStore, _logger));
        public Services.Workshop.WorkshopShareService WorkshopShareService =>
            _workshopShareService ?? (_workshopShareService =
                new Services.Workshop.WorkshopShareService(this, WorkshopSubmissionClient, WorkshopIdentityStore, _logger));
        public Services.Workshop.WorkshopGameMatcher CreateWorkshopGameMatcher() =>
            new Services.Workshop.WorkshopGameMatcher(
                () => _achievementDataService?.GetAllCachedGameDataForLookup(),
                () => PlayniteApi?.Database?.Games);
        public ThemeIntegrationService ThemeIntegrationService => _themeIntegrationService;
        public ThemeIntegrationService ThemeUpdateService => _themeIntegrationService;

        /// <summary>
        /// Santodan: checks for a newer fork release on request. StartPage Enhanced finds this method by
        /// its name when its updates button is pressed, so keep the name, no parameters and public.
        /// </summary>
        public Task<string> CheckForUpdatesNow() =>
            Task.Run(() => _forkReleaseMonitor?.CheckForForkReleaseAsync(manual: true) ?? Task.FromResult<string>(null));
        public TagSyncService TagSyncService => _tagSyncService;
        internal RefreshEntryPoint RefreshEntryPoint => _refreshCoordinator;
        internal Services.Friends.IFriendCacheManager FriendCacheManager => _friendCacheManager;

        /// <summary>The friend lists the theme and the friends widgets read; null before the theme services start.</summary>
        internal Services.Friends.FriendListsSource FriendLists => _themeIntegrationService?.FriendLists;
        public static PlayniteAchievementsPlugin Instance { get; private set; }

        /// <summary>
        /// Event raised when plugin settings are saved. Used to refresh UI components
        /// that display authentication status or other settings-dependent information.
        /// </summary>
        public static event EventHandler SettingsSaved;
        public static event EventHandler<AchievementUnlockedEventArgs> AchievementUnlocked;

        internal IDisposable SuspendNewGameAutoRefresh(string reason = null)
        {
            Interlocked.Increment(ref _suspendNewGameAutoRefreshCount);
            return new ActionOnDispose(() =>
                Interlocked.Decrement(ref _suspendNewGameAutoRefreshCount));
        }

        private sealed class ActionOnDispose : IDisposable
        {
            private Action _dispose;

            public ActionOnDispose(Action dispose)
            {
                _dispose = dispose;
            }

            public void Dispose()
            {
                Interlocked.Exchange(ref _dispose, null)?.Invoke();
            }
        }

        /// <summary>
        /// Raises the SettingsSaved event to notify listeners that settings have changed. Every
        /// subscriber is a UI control, so when this is invoked from a background thread (e.g. a friend
        /// roster merge during refresh) the event is marshaled onto the UI dispatcher to avoid
        /// cross-thread access exceptions. On the UI thread it is raised inline as before.
        /// </summary>
        /// <param name="settingsWindow">
        /// The settings window saved, so any setting may have changed. Other saves are mostly view
        /// state (a Showcase page, a window position, a column ratio); listeners receive
        /// <see cref="SettingsWindowSave"/> as the event args only for this one.
        /// </param>
        public static void NotifySettingsSaved(bool settingsWindow = false)
        {
            var handler = SettingsSaved;
            if (handler == null)
            {
                return;
            }

            var args = settingsWindow ? SettingsWindowSave : EventArgs.Empty;
            var dispatcher = Instance?.PlayniteApi?.MainView?.UIDispatcher;
            if (dispatcher != null && !dispatcher.CheckAccess())
            {
                dispatcher.BeginInvoke(new Action(() => handler.Invoke(null, args)));
                return;
            }

            handler.Invoke(null, args);
        }

        /// <summary>The <see cref="SettingsSaved"/> args of a settings window save.</summary>
        public static readonly EventArgs SettingsWindowSave = new EventArgs();

        public static void NotifyAchievementUnlocked(AchievementUnlockedEventArgs args)
        {
            if (args == null)
            {
                return;
            }

            // Runs before the dispatcher marshal so the store write stays off the UI thread, and
            // before the subscriber check so it happens whether or not anything is listening.
            ClearGoalForUnlock(args);

            var handler = AchievementUnlocked;
            if (handler == null)
            {
                return;
            }

            var dispatcher = Instance?.PlayniteApi?.MainView?.UIDispatcher;
            if (dispatcher != null && !dispatcher.CheckAccess())
            {
                dispatcher.BeginInvoke(new Action(() => handler.Invoke(null, args)));
                return;
            }

            handler.Invoke(null, args);
        }

        /// <summary>
        /// A goal is something still to be earned, so unlocking it retires the goal. Skips the
        /// synthetic notifications (previews, test fires, the game-complete banner) and friend
        /// unlocks, none of which represent the user earning that achievement. Progress updates
        /// are skipped too: the achievement is still locked.
        /// </summary>
        private static void ClearGoalForUnlock(AchievementUnlockedEventArgs args)
        {
            if (args.IsPreview ||
                args.IsTestFire ||
                args.IsFriendUnlock ||
                args.IsProgressUpdate ||
                args.IsGameCompleted ||
                args.PlayniteGameId == Guid.Empty ||
                string.IsNullOrWhiteSpace(args.ApiName))
            {
                return;
            }

            try
            {
                Instance?.AchievementOverridesService?.PruneUnlockedGoals(
                    args.PlayniteGameId,
                    new[] { args.ApiName });
            }
            catch (Exception ex)
            {
                Instance?._logger?.Error(ex, $"Failed clearing goal for unlocked achievement '{args.ApiName}'.");
            }
        }

        /// <summary>
        /// The machine-independent names for a game that an exported .pa file carries: the
        /// servicing provider's identity from the cache, and the library's name and platform as a
        /// fallback for games no provider services.
        /// </summary>
        private IReadOnlyList<PortableGameKey> ResolvePortableGameKeys(Guid gameId)
        {
            var keys = new List<PortableGameKey>();
            var game = PlayniteApi?.Database?.Games?.Get(gameId);
            var platform = game?.Platforms?.FirstOrDefault()?.Name;

            var data = _achievementDataService?.GetRawGameAchievementData(gameId);
            if (data != null && !string.IsNullOrWhiteSpace(data.ProviderKey) &&
                (data.AppId > 0 || !string.IsNullOrWhiteSpace(data.ProviderGameKey)))
            {
                keys.Add(new PortableGameKey
                {
                    ProviderKey = data.ProviderKey,
                    ProviderPlatformKey = string.IsNullOrWhiteSpace(data.ProviderPlatformKey) ? null : data.ProviderPlatformKey,
                    ProviderGameId = data.AppId > 0 ? data.AppId : (int?)null,
                    ProviderGameKey = string.IsNullOrWhiteSpace(data.ProviderGameKey) ? null : data.ProviderGameKey,
                    Name = game?.Name ?? data.GameName,
                    Platform = platform
                });
            }

            var name = game?.Name ?? data?.GameName;
            if (!string.IsNullOrWhiteSpace(name))
            {
                keys.Add(new PortableGameKey { Name = name, Platform = platform });
            }

            return keys;
        }

        private bool UsesCustomAchievementNotification(AchievementUnlockedEventArgs args)
        {
            if (args == null || args.IsPreview || args.IsFriendUnlock || args.IsGameCompleted)
            {
                return false;
            }

            var localSettings = ProviderRegistry.Settings<Providers.Local.LocalSettings>();
            if (localSettings?.EnableActiveGameMonitoring != true || localSettings.UseUpstreamNotificationTemplate)
            {
                return false;
            }

            return _settingsViewModel?.Settings?.Persisted?.DisabledRealtimeNotificationGameIds?
                .Contains(args.PlayniteGameId) != true;
        }

        private void HandlePolledAchievementUnlocked(AchievementUnlockedEventArgs args)
        {
            if (UsesCustomAchievementNotification(args))
            {
                try
                {
                    var localSettings = ProviderRegistry.Settings<Providers.Local.LocalSettings>();
                    var game = PlayniteApi?.Database?.Games?.Get(args.PlayniteGameId);
                    var notificationRarity = args.GlobalPercent.HasValue
                        ? AchievementRarityResolver.GetDetailText(
                            args.GlobalPercent,
                            RarityTierExtensions.TryParse(args.RarityTier, out var rarityTier)
                                ? rarityTier
                                : RarityTier.Common)
                        : args.RarityTier;
                    _notifications?.ShowLocalAchievementUnlocked(
                        args.GameName ?? game?.Name,
                        new[]
                        {
                            new AchievementUnlockNotificationItem(
                                args.DisplayName ?? args.ApiName,
                                args.IconPath,
                                args.Description,
                                args.Points ?? args.ScaledPoints,
                                notificationRarity,
                                args.TrophyType)
                        },
                        localSettings?.UnlockSoundPath,
                        notificationProviderKey: args.ProviderKey,
                        game: game,
                        progressContext: args);
                    args.SuppressStandardToast = true;
                    ForkLog.Wrap(_logger)?.Info(
                        $"[AchievementNotification] Upstream poll detection routed to custom notification: game={args.GameName}, provider={args.ProviderKey}, achievement={args.DisplayName ?? args.ApiName}.");
                    AchievementNotificationDebugLog.Info(
                        $"Detection routed to custom notification: game='{args.GameName}', gameId='{args.PlayniteGameId}', " +
                        $"provider='{args.ProviderKey}', achievement='{args.DisplayName ?? args.ApiName}', iconPresent='{!string.IsNullOrWhiteSpace(args.IconPath)}'.");
                }
                catch (Exception ex)
                {
                    ForkLog.Wrap(_logger)?.Error(ex, "[AchievementNotification] Failed to render upstream poll detection with the custom notification.");
                    AchievementNotificationDebugLog.Error(ex, "Failed to route a detected unlock to the custom notification renderer.");
                }
            }

            // Keep the v3 event pipeline active for screenshots, recordings, cache consumers,
            // friend notifications, and completion events. ToastNotificationService suppresses
            // only its own on-screen toast when the custom renderer owns this unlock.
            NotifyAchievementUnlocked(args);
        }

        private void TryWarmCustomDataCache()
        {
            if (_gameCustomDataStore == null)
            {
                return;
            }

            try
            {
                // Before the warm, so the warm caches the upgraded rows rather than rows this is
                // about to replace. Reads already normalize every record to the current schema on
                // the way out; this writes that result back, which is what stops the migration
                // backup arming on every launch for a game the user has never edited.
                using (PerfScope.StartStartup(_logger, "PluginCtor.CustomDataSchemaUpgrade", thresholdMs: 50))
                {
                    _gameCustomDataStore.UpgradeStoredRecordsToCurrentSchema();
                }

            }
            catch (Exception ex)
            {
                _logger?.Warn(ex, "Failed to upgrade stored game custom-data records during plugin startup.");
            }

            // Off the UI thread: a caller that needs every row first waits for this read rather
            // than starting its own.
            var store = _gameCustomDataStore;
            Task.Run(() =>
            {
                try
                {
                    using (PerfScope.StartStartup(_logger, "PluginCtor.CustomDataWarmup", thresholdMs: 50))
                    {
                        store.EnsureCacheLoaded();
                    }
                }
                catch (Exception ex)
                {
                    _logger?.Warn(ex, "Failed to warm game custom-data cache during plugin startup.");
                }
            });
        }

        /// <summary>
        /// Directory containing the plugin's shipped localization dictionaries, resolved
        /// from the installed assembly location. Returns null when it cannot be resolved.
        /// </summary>
        private string GetPluginLocalizationDirectory()
        {
            var installDirectory = GetPluginInstallDirectory();
            return string.IsNullOrEmpty(installDirectory)
                ? null
                : Path.Combine(installDirectory, "Localization");
        }

        /// <summary>
        /// The extension's install directory (where the plugin dll, the bundled sounds and the sound
        /// host exe live), resolved from the assembly location. Null when it cannot be resolved.
        /// </summary>
        internal string GetPluginInstallDirectory()
        {
            try
            {
                var installDirectory = Path.GetDirectoryName(typeof(PlayniteAchievementsPlugin).Assembly.Location);
                return string.IsNullOrEmpty(installDirectory) ? null : installDirectory;
            }
            catch (Exception ex)
            {
                _logger?.Debug(ex, "Failed to resolve plugin install directory.");
                return null;
            }
        }

        private void OnSettingsSavedForUnlockSounds(object sender, EventArgs e)
        {
            try
            {
                _unlockSounds?.ApplySettings();
            }
            catch (Exception ex)
            {
                _logger?.Debug(ex, "Applying unlock sound settings failed.");
            }
        }

        // Profile widget images picked before the content-addressed store existed (raw paths, or
        // the old fixed avatar/background slots) are copied in once at startup; the rewritten
        // paths are saved so the copy never repeats.
        private void MigrateShowcaseImages()
        {
            try
            {
                var showcase = _settingsViewModel?.Settings?.Persisted?.Showcase;
                if (showcase != null && _showcaseImageStore.MigrateAndPrune(showcase))
                {
                    SavePluginSettings(_settingsViewModel.Settings);
                }
            }
            catch (Exception ex)
            {
                _logger?.Debug(ex, "Migrating showcase images failed.");
            }
        }

        /// <summary>Saves the tagging settings after a library write; see the view model's method.</summary>
        public void SaveTaggingSettings()
        {
            try
            {
                _settingsViewModel?.SaveTaggingSettings();
            }
            catch (Exception ex)
            {
                _logger?.Warn(ex, "Failed to save the tagging settings.");
            }
        }

        public void PersistSettingsForUi()
        {
            PersistSettingsForUiSilently();
            NotifySettingsSaved();
        }

        /// <summary>
        /// Persists state changed by an already-active overview without broadcasting a global
        /// settings refresh. Overview interactions (selection, filters, sort/layout state) update
        /// their own view directly; broadcasting here rebuilds the snapshot and can replace the
        /// active manual ordering.
        /// </summary>
        public void PersistSettingsForUiSilently()
        {
            try
            {
                _providerRegistry?.PersistAllProviderSettings(false);
                SavePluginSettings(_settingsViewModel.Settings);
            }
            catch (Exception ex)
            {
                _logger?.Warn(ex, "Failed to persist plugin settings.");
            }
        }

        // Public bridge method for external helpers/themes that used to target SuccessStory via reflection.
        // AnikiHelper (PlayniteAchievements-based) will call this when available.
        // AnikiHelper's bridge reflects the name "RequestSingleGameScanAsync"; keep this alias
        // so its per-game refresh keeps working.
        public Task RequestSingleGameScanAsync(Guid playniteGameId)
        {
            return RequestSingleGameRefreshAsync(playniteGameId);
        }

        public Task RequestSingleGameRefreshAsync(Guid playniteGameId)
        {
            return _refreshCoordinator?.ExecuteAsync(new RefreshRequest
            {
                Mode = RefreshModeType.Single,
                SingleGameId = playniteGameId,
                SurfaceUserNotices = true
            }) ?? Task.CompletedTask;
        }

        // Invoked by AchievementHotkeyService on F5. Refreshes the plugin view shown in the
        // active/topmost window (the single-game View Achievements window, or the Overview as a
        // standalone window or open sidebar view) regardless of which element holds focus.
        // Returns true when a plugin view handled it, so the service can suppress Playnite's own
        // F5 library update.
        private bool TryRefreshActivePluginView()
        {
            // Invoked synchronously from the hotkey input filter, which must never see a throw.
            // The window/visual-tree walk below can fault while the tree is partially built during
            // startup; fail closed (key not handled) and log rather than escaping into the pipeline.
            try
            {
                var window = Application.Current?.Windows
                    .OfType<Window>()
                    .FirstOrDefault(w => w.IsActive)
                    ?? Application.Current?.MainWindow;
                if (window == null)
                {
                    return false;
                }

                // View Achievements is always its own window; the Overview is either its own window
                // or hosted inside Playnite's main window as the sidebar view.
                var singleGame = VisualTreeHelpers.FindVisualChild<ViewAchievementsControl>(window);
                if (singleGame != null && singleGame.IsVisible)
                {
                    singleGame.TriggerHotkeyRefresh();
                    return true;
                }

                var friendsSingleGame = VisualTreeHelpers.FindVisualChild<ViewFriendsAchievementsControl>(window);
                if (friendsSingleGame != null && friendsSingleGame.IsVisible)
                {
                    friendsSingleGame.TriggerHotkeyRefresh();
                    return true;
                }

                var overview = VisualTreeHelpers.FindVisualChild<OverviewControl>(window);
                if (overview != null && overview.IsVisible)
                {
                    overview.TriggerHotkeyRefresh();
                    return true;
                }

                return false;
            }
            catch (Exception ex)
            {
                _logger?.Debug(ex, "Failed to refresh active plugin view from hotkey.");
                return false;
            }
        }

        // Invoked by AchievementHotkeyService on the category-mode hotkey. Flips category mode on
        // an eligible achievement grid hosted by the active/topmost window (a plugin window, or
        // the Overview sidebar view inside Playnite's main window) regardless of which element
        // holds focus. A grid whose keyboard focus scope contains the caret wins over the others;
        // otherwise the first eligible grid in visual order is used. Returns true when a grid
        // flipped, so the service can mark the key handled; unrelated windows report false and
        // the key passes through.
        private bool TryFlipCategoryModeInActiveView()
        {
            // Invoked synchronously from the hotkey input filter, which must never see a throw.
            // The window/visual-tree walk below can fault while the tree is partially built during
            // startup; fail closed (key not handled) and log rather than escaping into the pipeline.
            try
            {
                var window = Application.Current?.Windows
                    .OfType<Window>()
                    .FirstOrDefault(w => w.IsActive)
                    ?? Application.Current?.MainWindow;
                if (window == null)
                {
                    return false;
                }

                var grids = VisualTreeHelpers.FindVisualChildren<Views.Controls.AchievementDataGridControl>(window)
                    .OrderByDescending(grid => grid.IsKeyboardFocusWithin);
                foreach (var grid in grids)
                {
                    if (grid.TryFlipCategoryModeFromHotkey())
                    {
                        return true;
                    }
                }

                return false;
            }
            catch (Exception ex)
            {
                _logger?.Debug(ex, "Failed to flip category mode from hotkey.");
                return false;
            }
        }

        public PlayniteAchievementsPlugin(IPlayniteAPI api) : base(api)
        {
            // Initialize logging system first
            var pluginUserDataPath = GetPluginUserDataPath();
            PluginLogger.Initialize(pluginUserDataPath);
            // Before the first scope below, so a traced session covers startup too.
            PerfScope.ConfigureTracing(pluginUserDataPath);
            MemoryDiagnostics.ConfigureTracing(pluginUserDataPath);
            Services.YearReview.YearReviewAvailability.Configure(pluginUserDataPath);
            _logger = PluginLogger.GetLogger(nameof(PlayniteAchievementsPlugin));
            Services.ThemeMigration.Ps5TrophyProgressBridge.Register();
            _themeControlRegistry = new ThemeControlRegistry();
            _resourceService = new AchievementResourceService(_logger);
            // Search over every long list the plugin shows; class handlers, so once per process.
            Views.Helpers.SelectorSearch.Register();

            using (PerfScope.StartStartup(_logger, "PluginCtor.Total", thresholdMs: 50))
            {
                Properties = _pluginProperties;

                Instance = this;
                _logger.Info("PlayniteAchievementsPlugin initializing...");

                // Widgets' control bar choices are saved in their own options across restarts.
                // Set before any view exists: start page widgets build their bars at startup,
                // and an adapter created without the store never reads its saved state.
                ViewModels.Showcase.Widgets.ShowcaseControlBarStates.Store =
                    Services.Showcase.ShowcaseControlBarStateStore.Instance;

                // Stamps which build produced this log. Diagnostic packages are rebuilt far more
                // often than the version changes, so several materially different builds share
                // one file name -- and a capture was read against the wrong one because the only
                // way to tell them apart was which tags happened to be missing. The assembly's
                // own timestamp distinguishes builds packed minutes apart.
                try
                {
                    var assembly = System.Reflection.Assembly.GetExecutingAssembly();
                    var built = System.IO.File.GetLastWriteTimeUtc(assembly.Location);
                    _logger.Info(
                        $"[Build] version={assembly.GetName().Version} " +
                        $"builtUtc={built:yyyy-MM-dd HH:mm:ss} " +
                        $"tracing={Common.PerfScope.PerfTracingEnabled}");
                }
                catch (Exception ex)
                {
                    _logger.Debug(ex, "Could not stamp the build into the log.");
                }

                // Before anything reads the library or a preset folder, so the library's first
                // reconcile sees every preset at its current place.
                MigrateLibraryFolders(pluginUserDataPath);

                // Phase 1: Load settings and chart plumbing used by theme controls.
                using (PerfScope.StartStartup(_logger, "PluginCtor.SettingsLoad", thresholdMs: 50))
                {
                    _settingsViewModel = new PlayniteAchievementsSettingsViewModel(this);
                }

                InitializeIconCacheLocation(pluginUserDataPath);

                AchievementRarityResolver.RoundDisplayPercentages =
                    _settingsViewModel?.Settings?.Persisted?.RoundRarityPercentages ?? false;

                FormattingCulture.Initialize(() => _settingsViewModel?.Settings?.Persisted?.GlobalLanguage);
                StartPageGameContextMenuBridge.Initialize();

                // NECESSARY TO MAKE SURE CHARTS WORK
                var Circle = LiveCharts.Wpf.DefaultGeometries.Circle;
                var panel = new WpfToolkit.Controls.VirtualizingWrapPanel();
                // NECESSARY DO NOT REMOVE

                // Configure LiveCharts mapper for PieSliceChartData so the tooltip can bind to custom data
                var pieSliceMapper = Mappers.Pie<PieSliceChartData>()
                    .Value(data => data.ChartValue);
                Charting.For<PieSliceChartData>(pieSliceMapper);

                var settings = _settingsViewModel.Settings;
                _manualSourceRegistry = new ManualSourceRegistry(_logger, settings, PlayniteApi, pluginUserDataPath);

                // User-defined custom providers resolve through static hooks so the registry and
                // the icon converter stay free of the store type (both are linked into the tests).
                _customProviderStore = new Services.CustomProviders.CustomProviderStore(pluginUserDataPath, _logger);
                _linkedFileSchemaStore = new Services.LinkedFiles.LinkedFileSchemaStore(pluginUserDataPath, _logger);
                ProviderRegistry.CustomProviderResolver = ResolveCustomProviderVisuals;
                Views.Converters.ProviderIconConverter.CustomGeometryResolver = id => _customProviderStore?.GetGeometry(id);
                Views.Converters.ProviderIconConverter.CustomGeometryVersionResolver = id => _customProviderStore?.GetVersion(id) ?? 0;

                // Metadata state lives in the cache database, which exists only later; the store
                // starts empty and is attached to it below. TrueGaming takes it as a shared service.
                _metadataState = new Services.Metadata.MetadataStateStore(_logger);

                // Create provider registry
                var steamApiTokenService = new SteamApiTokenService(_logger);
                _providerRegistry = new ProviderRegistry(
                    settings,
                    ProviderDisplayOrder,
                    _logger,
                    _manualSourceRegistry,
                    _metadataState, steamApiTokenService);
                _providerRegistry.SyncFromSettings(settings.Persisted);
                AchievementNotificationDebugLog.Initialize(pluginUserDataPath);
                var startupNotificationSettings = ProviderRegistry.Settings<Providers.Local.LocalSettings>();
                AchievementNotificationDebugLog.SetEnabled(startupNotificationSettings?.EnableOverlayDebugLogging == true);
                PollingDebugLog.Configure(pluginUserDataPath, startupNotificationSettings?.EnablePollingDebugLogging == true,
                    startupNotificationSettings?.SampleProcessCpuThreads == true);
                AchievementNotificationDebugLog.LogSettingsSnapshot(
                    startupNotificationSettings,
                    settings.Persisted,
                    "plugin-startup",
                    force: true);
                settings.Persisted?.MigrateLegacyProviderFriends();
                _gameCustomDataStore = _settingsViewModel.GameCustomDataStore;
                _gameCustomDataStore.AttachRuntimeSettings(settings);
                _gameCustomDataStore.AttachCustomProviderCatalog(
                    id => _customProviderStore.TryGet(id, out var definition) ? definition : null,
                    definition => _customProviderStore.ImportIfMissing(definition));
                _gameCustomDataStore.AttachGameKeyResolver(ResolvePortableGameKeys);
                // The metadata folder's capstone art records move into the custom data database
                // before the state store reads them; the rest of the folder is rebuilt by refreshes.
                Services.Metadata.MetadataFolderRetirement.Run(pluginUserDataPath, _gameCustomDataStore, _logger);
                _metadataState.AttachCustomData(_gameCustomDataStore);
                AchievementTagRegistry.SetGlobal(settings.Persisted?.ResolveAchievementTags());
                var tagStore = _gameCustomDataStore;
                AchievementTagRegistry.SetGameResolver(gameId =>
                    tagStore.TryLoad(gameId, out var tagData) && tagData?.AchievementTags != null
                        ? (IReadOnlyList<AchievementTagDefinition>)tagData.AchievementTags
                        : Array.Empty<AchievementTagDefinition>());
                SettingsSaved += OnSettingsSavedForAchievementTags;
                TryWarmCustomDataCache();

                List<IDataProvider> providers;
                using (PerfScope.StartStartup(_logger, "PluginCtor.ProviderCreation", thresholdMs: 50))
                {
                    providers = _providerRegistry.CreateProviders(settings, PlayniteApi, pluginUserDataPath);
                    _providerRegistry.CreateMetadataProviders(settings, PlayniteApi, pluginUserDataPath);
                    _metadataLinkStore = new Services.Metadata.MetadataLinkStore(_gameCustomDataStore, _metadataState, _logger);
                    Services.Achievements.AutoCapstoneTemplate.MetadataArtAccessor = _metadataLinkStore.GetCapstoneArtUrl;
                    Services.Achievements.AutoCapstoneTemplate.MetadataTextAccessor = _metadataLinkStore.GetCapstoneText;
                }

                // Steam-user discovery probes the filesystem and can take seconds on cold or
                // unavailable drives. Warm the menu snapshot in the background so Playnite's
                // UI-thread context-menu callback never has to perform that work.
                if (ShouldPreloadSantodanSteamUserMenu())
                    providers.OfType<Providers.Local.LocalSavesProvider>()
                        .FirstOrDefault()
                        ?.GetAvailableSteamAppCacheUsersForMenu();

                // Phase 3: Wire core services, refresh pipeline, and tagging.
                using (PerfScope.StartStartup(_logger, "PluginCtor.RefreshServiceCreation", thresholdMs: 50))
                {
                    _diskImageService = new DiskImageService(_logger, pluginUserDataPath, location: _iconCacheLocation);
                    CategoryDefaultImageResolver.DiskImageServiceAccessor = () => _diskImageService;
                    _managedCustomIconService = new ManagedCustomIconService(_diskImageService, _logger);
                    GameSummaryArtResolver.ManagedCustomIconServiceAccessor = () => _managedCustomIconService;
                    CategoryArtChainResolver.OverrideDisplayPathResolver =
                        (storedValue, gameId, displayMode) => _managedCustomIconService
                            .ResolveCategoryArtDisplayPath(storedValue, gameId, displayMode);
                    _notificationImageStore = new NotificationImageStore(_diskImageService, _logger);
                    _fallbackIconStore = new FallbackIconStore(_diskImageService, _logger);
                    _showcaseImageStore = new ShowcaseImageStore(pluginUserDataPath, _logger);
                    MigrateShowcaseImages();
                    // Read through Settings.Persisted on every call: the settings dialog mutates the
                    // live instance and CancelEdit replaces it wholesale.
                    AchievementIconResolver.LockedFallbackPathAccessor =
                        () => Settings?.Persisted?.LockedFallbackIconPath;
                    AchievementIconResolver.HiddenFallbackPathAccessor =
                        () => Settings?.Persisted?.HiddenFallbackIconPath;
                    AchievementIconService.BorrowedIconPathAccessor =
                        (gameId, apiName) => _metadataLinkStore?.GetBorrowedIconPath(gameId, apiName);
                    ShowcaseProfileResolver.ProfileUrlBuilder = BuildProviderProfileUrl;
                    ShowcaseProfileResolver.CurrentUserProfileNames = ReadCurrentUserProfileNames;
                    _imageService = new MemoryImageService(_logger, _diskImageService);
                    _rayTrackService = new RayTrackService(_logger, _imageService);
                    _gameCustomDataStore.AttachManagedCustomIconService(_managedCustomIconService);
                    _gameCustomDataStore.AttachNotificationImageStore(_notificationImageStore);

                    _refreshService = new RefreshRuntime(api, settings, _logger, this, providers, _diskImageService, _managedCustomIconService, _providerRegistry, ProviderRefreshOrder, onRefreshCompleted: payload => HandleRefreshAuthNotifications(payload));
                    _refreshService.UserNotice = message => _notifications?.ShowRefreshNotice(message);
                    _refreshService.MetadataOverlay = new Services.Metadata.MetadataOverlay(
                        () => _providerRegistry.GetMetadataProviders(),
                        () => Settings?.Persisted,
                        _metadataLinkStore,
                        _logger,
                        (gameId, art, ct) => CategoryDefaultArtDownloader.DownloadAsync(_diskImageService, gameId, art, _logger, ct),
                        gameId => _cacheManager?.LoadGameData(gameId.ToString()),
                        (gameId, sourceKey, lists, force, ct) =>
                            _refreshService.IconService.PopulateMetadataSourceIconCacheAsync(gameId, sourceKey, lists, force, ct),
                        (gameId, sourceKey) => _refreshService.IconService.DeleteMetadataSourceIconCache(gameId, sourceKey),
                        (game, data, ct) =>
                            _providerRegistry.TryGetProvider(data?.ProviderKey, out var servicing) &&
                            servicing is IEnglishTitleSource englishSource
                                ? englishSource.GetEnglishTitlesAsync(game, data, ct)
                                : System.Threading.Tasks.Task.FromResult<IList<AchievementDetail>>(null),
                        usedIcons => _refreshService.IconService.DeleteUnusedMetadataListFolders(usedIcons));
                    _cacheManager = _refreshService.Cache;
                    InitializeIconCacheRelocation();
                    _metadataState.AttachDatabase(_cacheManager as Services.Cache.IMetadataStateDatabase);
                    _friendCacheManager = _cacheManager as Services.Friends.IFriendCacheManager;

                    ((ICacheReadOptimizations)_cacheManager).Feed.AchievementDataChanged += (_, change) =>
                    {
                        if (!change.Touches(Services.Database.AchievementQuery.CurrentUser))
                        {
                            return;
                        }

                        // Scoped changes arrive in bursts -- one per custom-data edit -- and each
                        // start-page invalidation makes every live widget re-pull a library
                        // snapshot, so the burst collapses through the coalescer. A full change
                        // is a bulk event, not a burst, so it lands immediately.
                        if (!change.IsFull)
                        {
                            ScheduleStartPageInvalidate("data change");
                        }
                        else
                        {
                            InvalidateStartPageData("full data change");
                        }

                        ScheduleRetentionDiagnostics();
                    };
                    // Bitmap eviction is scoped instead of wholesale: normal refreshes never
                    // rewrite icon files in place (in-place overwrites are handled by the
                    // DiskImageService.ImageFileOverwritten hook inside MemoryImageService), so
                    // only true resets wipe the memory cache and removals evict per game.
                    _cacheManager.CacheDeltaUpdated += (_, args) =>
                    {
                        try
                        {
                            switch (args?.OperationType)
                            {
                                case CacheDeltaOperationType.FullReset:
                                    _imageService?.Clear();
                                    break;
                                case CacheDeltaOperationType.Remove:
                                    _imageService?.EvictByUriSegment(args.Key);
                                    break;
                            }
                        }
                        catch { }
                    };
                    _achievementOverridesService = new AchievementOverridesService(
                        _gameCustomDataStore,
                        _cacheManager,
                        _logger);
                    _achievementMarkerToggle = new AchievementMarkerToggle(
                        _achievementOverridesService,
                        () => _settingsViewModel?.Settings?.Persisted,
                        () => _gameCustomDataStore,
                        gameId => _cacheManager?.LoadGameData(gameId.ToString()));
                    _achievementDataService = new AchievementDataService(
                        _cacheManager,
                        PlayniteApi,
                        _settingsViewModel.Settings,
                        _logger,
                        _gameCustomDataStore);
                    _gameCustomDataStore.AttachAchievementDataService(_achievementDataService);
                    _gameCustomDataStore.AttachChangeFeed((_cacheManager as Services.Cache.CacheManager)?.Feed);

                    // Linked files are read after each refresh's provider work, for the games it covers.
                    _linkedFileSyncService = new Services.LinkedFiles.LinkedFileSyncService(
                        _gameCustomDataStore,
                        _achievementOverridesService,
                        _achievementDataService,
                        _cacheManager,
                        _manualSourceRegistry,
                        _settingsViewModel.Settings,
                        _logger,
                        _managedCustomIconService);
                    _refreshService.LinkedFilePass = (scope, cancel) => _linkedFileSyncService.RunPassAsync(scope, cancel);

                    _notifications = new NotificationPublisher(api, settings, _logger);
                    _forkReleaseMonitor = new Services.ReleaseMonitoring.ForkReleaseMonitor(
                        api,
                        settings,
                        _notifications,
                        () => PersistSettingsForUiSilently(),
                        _logger);
                    _refreshCoordinator = new RefreshEntryPoint(
                        _refreshService,
                        _logger,
                        runWithProgressWindow: ShowRefreshProgressControlAndRun);

                    // The auto capstone stands for the achievements a refresh just rewrote, so it
                    // is brought back into step here: what it derives only changes when provider
                    // data does.
                    _autoCapstoneMaintainer = new AutoCapstoneMaintainer(
                        _gameCustomDataStore,
                        _achievementOverridesService,
                        gameId => _achievementDataService?.GetGameAchievementData(gameId),
                        wholeGame => AutoCapstoneTagRule.Resolve(_settingsViewModel?.Settings?.Persisted, wholeGame),
                        NotifyAchievementUnlocked,
                        _logger);
                    SettingsSaved += OnSettingsSavedForAutoCapstoneTags;
                    // One author for the editor's button and automatic generation alike.
                    _autoCapstoneAuthoring = new AutoCapstoneAuthoring(
                        _gameCustomDataStore,
                        _achievementOverridesService,
                        gameId => _achievementDataService?.GetGameAchievementData(gameId),
                        () => _managedCustomIconService,
                        () => AutoCapstoneText.Resolve(_settingsViewModel?.Settings?.Persisted),
                        wholeGame => AutoCapstoneTagRule.Resolve(_settingsViewModel?.Settings?.Persisted, wholeGame),
                        () => _metadataLinkStore,
                        () => _settingsViewModel?.Settings?.Persisted,
                        _logger);
                    _autoCapstoneTextService = new AutoCapstoneTextService(
                        _gameCustomDataStore,
                        () => _settingsViewModel?.Settings?.Persisted,
                        gameId => api.Database?.Games?.Get(gameId)?.Name
                            ?? _achievementDataService?.GetGameHeader(gameId)?.GameName,
                        GetPluginLocalizationDirectory(),
                        _logger);
                    SettingsSaved += OnSettingsSavedForAutoCapstoneText;
                    _autoCapstoneGenerator = new AutoCapstoneGenerator(
                        _gameCustomDataStore,
                        _achievementOverridesService,
                        _autoCapstoneAuthoring,
                        () => _settingsViewModel?.Settings?.Persisted?.EnableAutoCapstoneGeneration == true,
                        _logger);

                    // Maintained first and in line, so a capstone this refresh finished is announced
                    // before the refresh returns. Generation follows off the refresh's thread: a
                    // capstone it authors is worked out at authoring and has nothing to announce.
                    _refreshCoordinator.RefreshCompleted += gameIds =>
                    {
                        _autoCapstoneMaintainer?.Maintain(gameIds);
                        if (_autoCapstoneGenerator != null && gameIds != null)
                        {
                            // Art after generation, so a capstone authored now is not refreshed twice.
                            var ids = gameIds.ToList();
                            _ = Task.Run(async () =>
                            {
                                await _autoCapstoneGenerator.GenerateAsync(ids).ConfigureAwait(false);
                                if (_autoCapstoneAuthoring != null)
                                {
                                    await _autoCapstoneAuthoring.RefreshArtAsync(ids).ConfigureAwait(false);
                                }
                            });
                        }
                    };
                    _windowTracker = new ActiveGameWindowTracker(_logger);
                    var soundThemeResolver = new AchievementToastTemplateResolver(PlayniteApi, _logger);
                    var pluginInstallDirectory = GetPluginInstallDirectory();
                    _unlockSounds = new Services.Sound.UnlockSoundService(
                        settings,
                        new UnlockSoundResolver(
                            () => settings?.Persisted?.UnlockSounds,
                            () => soundThemeResolver.ResolveActiveThemeDirectories(Application.Current?.Resources),
                            UnlockSoundResolver.GetBundledSoundsDirectory(pluginInstallDirectory),
                            _logger,
                            () => settings?.Persisted?.AllowThemeUnlockSounds ?? true,
                            mode => soundThemeResolver.ResolveThemeDirectoriesForMode(
                                Application.Current?.Resources,
                                mode),
                            () => soundThemeResolver.ActiveThemeModeName),
                        pluginInstallDirectory,
                        _logger);
                    SettingsSaved += OnSettingsSavedForUnlockSounds;
                    // Bound a sound by the card it belongs to. Read through a delegate because the
                    // toast service is constructed below this one, and because the effective
                    // duration can come from a theme override rather than the setting.
                    _unlockSounds.MaxPlaybackSeconds =
                        () => _toastNotifications?.GetEffectiveToastDurationSecondsSafe();
                    _unlockSounds.ResolvePack = (providerKey, gameId) => Services.Sound.UnlockSoundScope.Resolve(
                        settings?.Persisted,
                        _gameCustomDataStore,
                        providerKey,
                        gameId);
                    _toastNotifications = new ToastNotificationService(
                        PlayniteApi,
                        settings,
                        _logger,
                        () => _resourceService.EnsureAchievementResourcesLoaded(_settingsViewModel.Settings),
                        GetProcessIdForGame,
                        _windowTracker,
                        _gameCustomDataStore,
                        // Late-bound: the recording service is constructed just below, but the
                        // toast service only ever invokes these from an unlock handler, long after
                        // the field is assigned.
                        e => _unlockRecordings?.WouldRequestClip(e) ?? false,
                        (e, capHeight) => _unlockRecordings?.TryCaptureAnchorFrame(e, capHeight),
                        e => _notifications?.CreateAchievementCaptureContent(e),
                        _unlockSounds);
                    _unlockRecordings = new Services.Recording.UnlockRecordingService(
                        PlayniteApi,
                        settings,
                        _logger,
                        pluginUserDataPath,
                        GetProcessIdForGame,
                        _toastNotifications,
                        key => Services.UI.ProviderNotificationPolicy.Resolve(settings?.Persisted, key).Recordings,
                        _windowTracker,
                        // Fails open while the provider registry is still being built: refusing to
                        // refresh a game we cannot classify is free, but refusing to capture one
                        // costs a clip that cannot be recovered afterwards. A linked file serves
                        // the game whether or not a provider does, matching the in-game monitor.
                        game => Providers == null || AnyProviderCapable(game) ||
                            _inGameMonitor?.LinkedFileSource?.TryRegister(game, null) != null,
                        // The sound host's pid, so the recorder excludes its process from clip
                        // captures, and its measured onsets, so composited chimes land where the
                        // live ones were heard.
                        () => _unlockSounds?.HostProcessId,
                        id => _unlockSounds?.TryGetAudibleOnsetUtc(id),
                        // Each game's own capture settings, read per session and per unlock.
                        gameId => _gameCustomDataStore != null && _gameCustomDataStore.TryLoad(gameId, out var data) ? data : null);
                    _captureLibraryService = new Services.Captures.CaptureLibraryService(
                        () => _settingsViewModel?.Settings?.Persisted,
                        _logger,
                        gameDirectoriesAccessor: ReadGameCaptureDirectories);
                    Services.Captures.AchievementCapturePathResolver.CaptureLibraryAccessor =
                        () => _captureLibraryService;
                    _inGameMonitor = new InGameAchievementMonitor(
                        PlayniteApi,
                        settings,
                        _logger,
                        _cacheManager,
                        _refreshService,
                        (request, policy) => _refreshCoordinator.ExecuteAsync(request, policy),
                        HandlePolledAchievementUnlocked);

                    // A running game's unlocks are announced by the monitor once its write or
                    // refresh returns, so a capstone that write finished is held for the monitor
                    // to send after the achievement that earned it.
                    _autoCapstoneMaintainer.DefersAnnouncements = gameId => _inGameMonitor?.IsMonitoring(gameId) == true;
                    _inGameMonitor.MaintainCapstones = gameId => _autoCapstoneMaintainer?.Maintain(gameId);
                    _inGameMonitor.TakeCapstoneAnnouncements = _autoCapstoneMaintainer.TakePendingAnnouncements;
                    _inGameMonitor.LinkedFileSource = new Services.LinkedFiles.LinkedFileProgressSource(
                        _gameCustomDataStore,
                        gameId => _achievementDataService?.GetGameAchievementData(gameId)?.Achievements,
                        _logger);
                    _inGameMonitor.ApplyUserOwnedObservations = (gameId, observations) =>
                        _achievementOverridesService?.ApplyUserOwnedObservations(gameId, observations) ?? (IReadOnlyList<string>)Array.Empty<string>();
                    _inGameMonitor.LoadGameDataWithCustomAchievements = gameId =>
                        _achievementDataService?.GetRawGameAchievementDataWithCustomAchievements(gameId);
                    _backgroundUpdates = new BackgroundUpdater(_refreshCoordinator, _refreshService, _cacheManager, settings, _logger, _notifications, null);

                    // Create tag sync service
                    _tagSyncService = new TagSyncService(
                        PlayniteApi,
                        _logger,
                        settings,
                        GetPluginLocalizationDirectory());
                    _tagSyncService.InitializeAndSubscribeTaggingSettings();

                    _filterExclusionRules = new FilterExclusionRuleService(
                        PlayniteApi,
                        _gameCustomDataStore,
                        settings,
                        _logger);

                    _fullscreenControllerNavigationService = new FullscreenControllerNavigationService(
                        PlayniteApi,
                        _logger);

                    _windowService = new PluginWindowService(
                        PlayniteApi,
                        _logger,
                        _refreshService,
                        _refreshCoordinator,
                        _cacheManager,
                        PersistSettingsForUi,
                        _achievementOverridesService,
                        _achievementDataService,
                        _gameCustomDataStore,
                        _settingsViewModel.Settings,
                        _manualSourceRegistry,
                        () => _resourceService.EnsureAchievementResourcesLoaded(_settingsViewModel.Settings),
                        _fullscreenControllerNavigationService,
                        // Created on first use, start page or not: it keeps the Overview's
                        // snapshot across closes, so a re-open with unchanged data reads nothing.
                        GetStartPageDataCoordinator);

                    _achievementHotkeyTargetResolver = new AchievementHotkeyTargetResolver(PlayniteApi, _logger);
                    _achievementHotkeyService = new AchievementHotkeyService(
                        PlayniteApi,
                        _settingsViewModel.Settings,
                        _achievementHotkeyTargetResolver,
                        _logger,
                        gameId => _windowService.ToggleViewAchievementsWindowFromHotkey(gameId),
                        gameId => _windowService.ToggleManageAchievementsViewFromHotkey(gameId),
                        ToggleOverviewWindowFromHotkey,
                        OpenSettingsViewFromHotkey,
                        TryFlipCategoryModeInActiveView,
                        TryRefreshActivePluginView,
                        runningGameId => _inGameMonitor?.FireTestNotification(runningGameId),
                        ToggleWorkshopTabWindow,
                        ToggleLibraryEditorWindow);

                    DiscoveredThemes = new ThemeDiscoveryCache(_logger, PlayniteApi);
                    _themeAutoMigrationService = new ThemeAutoMigrationService(
                        _logger,
                        PlayniteApi,
                        DiscoveredThemes,
                        _settingsViewModel.Settings,
                        () => SavePluginSettings(_settingsViewModel.Settings),
                        themeName => _notifications?.ShowThemeAutoMigrated(themeName));

                    SubscribePluginEventHandlers();
                }

                // Phase 4: Connect theme runtime services and custom controls.
                using (PerfScope.StartStartup(_logger, "PluginCtor.ThemeServicesWiring", thresholdMs: 50))
                {
                    Action<Guid?> requestUpdate = (id) => _themeIntegrationService?.RequestUpdate(id);

                    _fullscreenWindowService = new FullscreenWindowService(
                        PlayniteApi,
                        _settingsViewModel.Settings,
                        requestUpdate);

                    _themeIntegrationService = new ThemeIntegrationService(
                        PlayniteApi,
                        _refreshService,
                        _achievementDataService,
                        _refreshCoordinator,
                        _settingsViewModel.Settings,
                        _fullscreenWindowService,
                        _logger,
                        _windowService.RunRefreshWithGlobalProgressAsync,
                        gameId => _windowService.OpenManageAchievementsView(gameId, ManageAchievementsTab.Overview),
                        _cacheManager as Services.Friends.IFriendCacheManager,
                        _achievementHotkeyTargetResolver.ResolveRunningGame,
                        ToggleAchievementCapstoneFromTheme,
                        target => _achievementMarkerToggle.ToggleGoal(target),
                        _captureLibraryService);

                    SubscribeDatabaseEventHandlers();

                    AddSettingsSupport(new AddSettingsSupportArgs
                    {
                        SourceName = "PlayniteAchievements",
                        SettingsRoot = "Settings"
                    });

                    AddCustomElementSupport(new AddCustomElementSupportArgs
                    {
                        ElementList = _themeControlRegistry.GetSupportedElementNames(),
                        SourceName = "PlayniteAchievements"
                    });
                }

                // Initialize top panel item for popout window
                _topPanelItem = new PlayniteAchievementsTopPanelItem(
                    OpenOverviewWindow);

                _logger.Info("PlayniteAchievementsPlugin initialized.");
            }
        }

        public override ISettings GetSettings(bool firstRunSettings)
        {
            _logger.Info($"GetSettings called, firstRunSettings={firstRunSettings}");
            return _settingsViewModel;
        }

        public override UserControl GetSettingsView(bool firstRunView)
        {
            try
            {
                _logger.Info($"GetSettingsView called, firstRunView={firstRunView}");
                // Pre-build the system font-family list off the UI thread so the first open of the
                // notification appearance tab doesn't block on the (slow) font enumeration.
                System.Threading.Tasks.Task.Run(
                    () => ViewModels.Settings.NotificationAppearanceEditorViewModel.PrewarmFontOptions());
                var control = new SettingsControl(
                    _settingsViewModel,
                    _logger,
                    this,
                    _providerRegistry,
                    (owner, currentValue) => _windowService?.PickColor(owner, currentValue));
                _logger.Info("GetSettingsView succeeded");
                return control;
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "GetSettingsView failed");
                throw;
            }
        }

        // === Overview ===

        // Playnite calls Opened on every visit to the sidebar view. One host for the session keeps
        // the overview built while another view is shown, so a visit only shows it again.
        private OverviewHostControl _overviewHost;

        public override IEnumerable<SidebarItem> GetSidebarItems()
        {
            if (_settingsViewModel?.Settings?.Persisted?.ShowSidebarButton != true)
            {
                yield break;
            }

            yield return new SidebarItem
            {
                Title = ResourceProvider.GetString("LOCPlayAch_Title_PluginName"),
                Type = SiderbarItemType.View,
                Icon = GetOverviewIcon(),
                Opened = () => _overviewHost ?? (_overviewHost = new OverviewHostControl(
                    () => new OverviewControl(PlayniteApi, _logger, _refreshService, _cacheManager, PersistSettingsForUi, _achievementOverridesService, _achievementDataService, _gameCustomDataStore, _refreshCoordinator, _settingsViewModel.Settings, OverviewLaunchContext.Sidebar, GetStartPageDataCoordinator),
                    _logger,
                    PlayniteApi,
                    _refreshService,
                    this))
            };

        }

        private FrameworkElement GetOverviewIcon()
        {
            return BrandIconFactory.CreateTrophyIcon(18);
        }

        // === Top Panel ===

        public override IEnumerable<TopPanelItem> GetTopPanelItems()
        {
            if (_settingsViewModel?.Settings?.Persisted?.ShowTopMenuBarButton == true)
            {
                yield return _topPanelItem;
            }
        }

        /// <summary>
        /// Resolves the started process id for a specific running game, or for the most recently
        /// started still-running game when <paramref name="gameId"/> is null or empty.
        /// </summary>
        private int? GetProcessIdForGame(Guid? gameId)
        {
            if (gameId.HasValue && gameId.Value != Guid.Empty)
            {
                // The tracker's learned pid (the process owning the game's foreground window)
                // beats the started pid, which is a dead bootstrapper for launcher-wrapped games.
                var learnedPid = _windowTracker?.TryGetProcessId(gameId.Value);
                if (learnedPid.HasValue)
                {
                    return learnedPid;
                }

                lock (_runningGamesLock)
                {
                    return _startedProcessIds.TryGetValue(gameId.Value, out var pid) ? pid : null;
                }
            }

            lock (_runningGamesLock)
            {
                return _runningGameOrder.Count > 0 &&
                       _startedProcessIds.TryGetValue(_runningGameOrder[0], out var newestPid)
                    ? newestPid
                    : null;
            }
        }

        private void TrackStartedGame(Game game, int? processId)
        {
            if (game == null)
            {
                return;
            }

            lock (_runningGamesLock)
            {
                _runningGameOrder.Remove(game.Id);
                _runningGameOrder.Insert(0, game.Id);
                _startedProcessIds[game.Id] = processId;
            }
        }

        private void UntrackStoppedGame(Game game)
        {
            if (game == null)
            {
                return;
            }

            lock (_runningGamesLock)
            {
                _runningGameOrder.Remove(game.Id);
                _startedProcessIds.Remove(game.Id);
            }
        }

        private bool AnyGameRunning()
        {
            lock (_runningGamesLock)
            {
                return _runningGameOrder.Count > 0;
            }
        }

        /// <summary>
        /// Holds library glow animations still while any game runs; Playnite sits behind the game,
        /// and the animations would keep it redrawing at the display's refresh rate.
        /// </summary>
        private void UpdateGlowGateForGames()
        {
            GlowAnimationGate.Post(
                PlayniteApi?.MainView?.UIDispatcher ?? System.Windows.Application.Current?.Dispatcher,
                () => GlowAnimationGate.SetGameRunning(AnyGameRunning()));
        }

        public override void OnGameStarted(OnGameStartedEventArgs args)
        {
            try
            {
                TrackStartedGame(args?.Game, args?.StartedProcessId);
                _windowTracker?.OnGameStarted(args?.Game, args?.StartedProcessId);
                UpdateGlowGateForGames();
                _achievementHotkeyTargetResolver?.NotifyGameStarted(args?.Game);
                _inGameMonitor?.Start(args?.Game);
                _unlockRecordings?.OnGameStarted(args?.Game);
            }
            catch (Exception ex)
            {
                _logger?.Debug(ex, "Failed to track started game for achievement hotkeys or in-game polling.");
            }
        }

        public override void OnGameStopped(OnGameStoppedEventArgs args)
        {
            try
            {
                // Detach exact-path watchers and cancel queued progress reads before clearing
                // session toasts or handing recording ownership to another running game.
                _inGameMonitor?.Stop(args?.Game);
            }
            catch (Exception ex)
            {
                _logger?.Debug(ex, $"Failed to stop in-game monitor for {args?.Game?.Name}.");
            }

            try
            {
                UntrackStoppedGame(args?.Game);
                if (args?.Game != null)
                {
                    _windowTracker?.OnGameStopped(args.Game.Id);
                }

                UpdateGlowGateForGames();
                if (args?.Game != null)
                {
                    _toastNotifications?.ClearPending(args.Game.Id);
                    _unlockRecordings?.OnGameStopped(args.Game, ResolveRecordingHandoffGame());
                }
                else
                {
                    _toastNotifications?.ClearPending();
                    _unlockRecordings?.OnGameStopped(null);
                }

                _achievementHotkeyTargetResolver?.NotifyGameStopped(args?.Game);
            }
            catch (Exception ex)
            {
                _logger?.Debug(ex, "Failed to track stopped game for achievement hotkeys.");
            }

            _ = RefreshStoppedGameAsync(args?.Game);
        }

        /// <summary>
        /// The recording handoff target when the capture-owning game stops: the still-running
        /// game the user last had in the foreground, else the most recently started still-running
        /// game (per the tracked start order).
        /// </summary>
        private Game ResolveRecordingHandoffGame()
        {
            List<Guid> order;
            lock (_runningGamesLock)
            {
                order = _runningGameOrder.ToList();
            }

            var stableForeground = _windowTracker?.StableForegroundGameId;
            if (stableForeground.HasValue && order.Contains(stableForeground.Value))
            {
                var foregroundGame = PlayniteApi?.Database?.Games?.Get(stableForeground.Value);
                if (foregroundGame != null)
                {
                    return foregroundGame;
                }
            }

            foreach (var gameId in order)
            {
                var game = PlayniteApi?.Database?.Games?.Get(gameId);
                if (game != null)
                {
                    return game;
                }
            }

            return null;
        }

        private async Task RefreshStoppedGameAsync(Game game)
        {
            if (game == null)
            {
                return;
            }

            // The game-close refresh runs a Single request, which bypasses user exclusions so a
            // manual single-game refresh can force an excluded game. Automatic refreshes must
            // honor the exclusion, so gate this path explicitly.
            var excludedGameIds = GameCustomDataLookup.GetExcludedRefreshGameIds(
                _settingsViewModel?.Settings?.Persisted,
                _gameCustomDataStore);
            if (excludedGameIds?.Contains(game.Id) == true)
            {
                _logger.Info($"Game stopped: {game.Name}; excluded from refreshes, skipping refresh.");
                return;
            }

            if (!AnyProviderCapable(game))
            {
                // A game tracked only by you still gets its game-close refresh when it has a
                // linked file: with no provider work the refresh reads the file and runs what
                // follows every refresh, the same as for any other game.
                if (_gameCustomDataStore?.LoadOrDefault(game.Id)?.LinkedFile != null)
                {
                    _logger.Info($"Game stopped: {game.Name}. Reading its linked file.");
                    await _refreshCoordinator.ExecuteAsync(new RefreshRequest
                    {
                        Mode = RefreshModeType.Single,
                        SingleGameId = game.Id
                    }).ConfigureAwait(false);
                    return;
                }

                _logger.Info($"Game stopped: {game.Name}; no enabled provider is capable, skipping refresh.");
                return;
            }

            // With other games still running the monitor may have a refresh in flight; wait for it
            // (bounded) because RefreshRuntime rejects concurrent runs rather than queueing them —
            // a blind execute would silently drop this game's final refresh.
            for (var waited = 0; waited < 60 && _refreshService?.IsRebuilding == true; waited += 5)
            {
                await Task.Delay(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
            }

            _logger.Info($"Game stopped: {game.Name}. Triggering refresh.");
            await _refreshCoordinator.ExecuteAsync(new RefreshRequest
            {
                Mode = RefreshModeType.Single,
                SingleGameId = game.Id
            }).ConfigureAwait(false);
        }

        private bool AnyProviderCapable(Game game)
        {
            var providers = Providers;
            if (providers == null)
            {
                return false;
            }

            foreach (var provider in providers)
            {
                try
                {
                    if (provider?.IsCapable(game) == true)
                    {
                        return true;
                    }
                }
                catch (Exception ex)
                {
                    _logger?.Debug(ex, $"Provider capability check failed for {provider?.ProviderKey}.");
                }
            }

            return false;
        }

        // === Lifecycle ===

        /// <summary>
        /// Logs the plugin build and host context once at startup, so a user-submitted log can be
        /// tied to a specific release without having to ask.
        /// </summary>
        private void LogStartupBanner()
        {
            try
            {
                _logger.Info(
                    $"[Startup] Playnite Achievements {Common.PluginManifest.Version ?? "<unknown>"}; " +
                    $"playnite={PlayniteApi?.ApplicationInfo?.ApplicationVersion?.ToString() ?? "<unknown>"}, " +
                    $"mode={PlayniteApi?.ApplicationInfo?.Mode.ToString() ?? "<unknown>"}, " +
                    $"portable={PlayniteApi?.ApplicationInfo?.IsPortable.ToString() ?? "<unknown>"}.");
            }
            catch (Exception ex)
            {
                _logger.Debug(ex, "[Startup] Could not log the startup banner.");
            }
        }

        public override void OnApplicationStarted(OnApplicationStartedEventArgs args)
        {
            using (PerfScope.StartStartup(_logger, "OnApplicationStarted", thresholdMs: 50))
            {
                _applicationStarted = true;
                Services.ThemeMigration.Ps5TrophyProgressBridge.SetAchievementDataResolver(id => _achievementDataService?.GetGameAchievementData(id));
                Services.ThemeMigration.Ps5TrophyProgressBridge.Start(PlayniteApi, _logger);

                // Measures the symptom rather than a suspected cause: every other timing here is
                // a scope around code someone already suspected, and a reported freeze was
                // repeatedly not inside one.
                Common.UiStallWatchdog.Start(_logger);

                // Names the dispatcher operations behind a startup stall, whichever plugin or
                // Playnite component queued them; no-op unless tracing is armed.
                Common.DispatcherOperationProbe.Arm(_logger, "startup", TimeSpan.FromSeconds(30));

                LogStartupBanner();

                // Before anything writes an icon: a move the last session left unfinished ends now.
                ResumeIconCacheMoveOnStartup();
                // Santodan: overrides of games removed before they were archived on removal.
                LocalSavesProvider.ArchiveOrphanedOverrides(
                    new HashSet<Guid>(PlayniteApi.Database.Games.Select(game => game.Id)));
                // Keep the fork release check off the startup UI thread (including proxy discovery).
                _ = Task.Run(() => _forkReleaseMonitor?.CheckForForkReleaseAsync() ?? Task.FromResult<string>(null));

                // Launch and preload the sound host off the UI thread so the first unlock plays with
                // no device-open or decode cost; a settings save re-applies the same step.
                System.Threading.Tasks.Task.Run(() => OnSettingsSavedForUnlockSounds(this, EventArgs.Empty));

                // Hourly look for newer versions of installed Workshop items; its first tick also
                // resolves the proxy for the Workshop host off the UI thread, so the first index
                // fetch from a settings page does not stall on WPAD.
                try
                {
                    _workshopUpdateChecker = _workshopUpdateChecker ?? new Services.Workshop.WorkshopUpdateChecker(this, _logger);
                    _workshopUpdateChecker.Start();
                }
                catch (Exception ex)
                {
                    _logger?.Warn(ex, "Failed starting the Workshop update checker.");
                }

                StartLibraryMigration();

                // Hold looping glow animations still while Playnite is minimized or in the tray.
                GlowAnimationGate.Post(
                    PlayniteApi?.MainView?.UIDispatcher ?? System.Windows.Application.Current?.Dispatcher,
                    () => GlowAnimationGate.TrackMainWindow(System.Windows.Application.Current?.MainWindow));

                // The friends overview snapshot is intentionally NOT warmed here: it is built
                // on demand by the first consumer (friends view or a theme friend binding) and
                // released when the last consumer detaches, so it only occupies memory while
                // something displays it.

                var dispatcher = PlayniteApi?.MainView?.UIDispatcher
                    ?? System.Windows.Application.Current?.Dispatcher;

                if (dispatcher != null)
                {
                    try
                    {
                        var selectedGames = PlayniteApi?.MainView?.SelectedGames?
                            .Where(g => g != null)
                            .Take(2)
                            .ToList();

                        if (selectedGames?.Count == 1)
                        {
                            var game = selectedGames[0];
                            _logger.Debug($"Requesting initial theme data for selected game: {game.Name}");
                            _settingsViewModel.Settings.SetSelectedGame(game);
                            _themeIntegrationService?.RequestUpdate(game.Id);
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger.Debug(ex, "Failed to populate initial theme data.");
                    }
                }
                else
                {
                    _logger.Warn("Could not obtain UI dispatcher; theme integration updates disabled");
                }

                try
                {
                    EnsureAchievementResourcesLoaded();
                    new AchievementToastTemplateResolver(PlayniteApi, _logger)
                        .LogActiveThemeOverrideDiagnostics("Startup");
                }
                catch (Exception ex)
                {
                    _logger?.Debug(ex, "Failed to log achievement toast theme override diagnostics.");
                }

                _achievementHotkeyService?.Start();

                // Delete the items of retired kinds and re-localize un-customized default tag
                // names to the current Playnite language; both need the database, which is only
                // open from this point on.
                try
                {
                    var removedRetired = _tagSyncService?.RemoveRetiredKinds() == true;
                    if (_tagSyncService?.RelocalizeDefaultTagNames() == true || removedRetired)
                    {
                        PersistSettingsForUi();
                    }
                }
                catch (Exception ex)
                {
                    _logger?.Error(ex, "Failed to re-localize default tag names.");
                }

                // Normalize un-customized notification header texts back to null so they
                // follow the current Playnite language.
                try
                {
                    var headerTextService = new NotificationHeaderTextService(
                        GetPluginLocalizationDirectory(),
                        _logger);
                    if (headerTextService.RelocalizeDefaultHeaderTexts(_settingsViewModel?.Settings?.Persisted))
                    {
                        PersistSettingsForUi();
                    }
                }
                catch (Exception ex)
                {
                    _logger?.Error(ex, "Failed to re-localize notification header texts.");
                }

                // Bring auto capstones still on default text in line with a language or template
                // change made since they were last applied, and their tags with a configured-tag
                // change a save did not finish applying.
                StartAutoCapstoneTextApply();
                StartAutoCapstoneTagsApply();
                StartAutoCapstoneMarkerRepair();

                _notificationImageStore?.PruneOrphans(
                    _settingsViewModel?.Settings?.Persisted,
                    _gameCustomDataStore?.LoadAll());

                _fallbackIconStore?.PruneOrphans(_settingsViewModel?.Settings?.Persisted);

                // Catch up on filter matches that moved while Playnite was closed. A steady
                // library writes nothing here.
                _filterExclusionRules?.QueueAll();

                // Auto-migrate themes that have been updated since the last migration.
                _themeAutoMigrationService?.ScheduleAutoMigration();

                RestartBackgroundUpdater();
            }
        }

        /// <summary>
        /// Asks, as the setting is switched on, whether the games already in the library should get
        /// their auto capstones now rather than one at a time as each next refreshes.
        /// </summary>
        /// <remarks>
        /// Runs on the tick, like tag sync does, so what it writes stays even if the settings are
        /// then cancelled; turning the setting off never removes a capstone either.
        /// </remarks>
        private void OfferAutoCapstonesForExistingGames()
        {
            if (_autoCapstoneGenerator == null)
            {
                return;
            }

            var answer = PlayniteApi.Dialogs.ShowMessage(
                ResourceProvider.GetString("LOCPlayAch_Settings_AutoCapstoneGeneration_ApplyToExisting"),
                ResourceProvider.GetString("LOCPlayAch_Title_PluginName"),
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);
            if (answer != MessageBoxResult.Yes)
            {
                return;
            }

            var gameIds = PlayniteApi.Database.Games
                .Where(game => game != null)
                .Select(game => game.Id)
                .ToList();

            PlayniteApi.Dialogs.ActivateGlobalProgress(
                async progress =>
                {
                    progress.ProgressMaxValue = gameIds.Count;
                    try
                    {
                        await _autoCapstoneGenerator
                            .GenerateAsync(
                                gameIds,
                                progress.CancelToken,
                                (done, total) => progress.CurrentProgressValue = done)
                            .ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        // Cancelled from the dialog: the games not reached get theirs as they
                        // next refresh.
                    }
                },
                new GlobalProgressOptions(ResourceProvider.GetString("LOCPlayAch_Settings_AutoCapstoneGeneration_Progress"))
                {
                    Cancelable = true,
                    IsIndeterminate = false
                });
        }

        private void OnSettingsSavedForAutoCapstoneText(object sender, EventArgs e) => StartAutoCapstoneTextApply();

        private void OnSettingsSavedForAutoCapstoneTags(object sender, EventArgs e) => StartAutoCapstoneTagsApply();

        private void OnSettingsSavedForAchievementTags(object sender, EventArgs e)
        {
            var updated = _settingsViewModel?.Settings?.Persisted?.ResolveAchievementTags();
            if (updated == null)
            {
                return;
            }

            var removed = AchievementTagRegistry.Global
                .Where(old => !AchievementTagHelper.IsDerivedTag(old.Key) &&
                              !updated.Any(definition => string.Equals(definition.Key, old.Key, StringComparison.OrdinalIgnoreCase)))
                .Select(old => old.Clone())
                .ToList();
            AchievementTagRegistry.SetGlobal(updated);
            if (removed.Count > 0)
            {
                _ = Task.Run(() => DemoteDeletedTags(removed));
            }
        }

        /// <summary>
        /// Moves tags deleted from the global list into the own list of each game whose
        /// achievements carry them, through the user's tag edits or the cached provider and source
        /// data, keeping their names, colors and icons. Other games are not touched, and a game
        /// that already defines the key keeps its own definition.
        /// </summary>
        private void DemoteDeletedTags(IReadOnlyList<AchievementTagDefinition> removed)
        {
            var store = _gameCustomDataStore;
            if (store == null)
            {
                return;
            }

            try
            {
                var gamesByKey = removed.ToDictionary(
                    definition => definition.Key,
                    definition => (_cacheManager as ICacheReadOptimizations)?.GetGameIdsWithTag(definition.Key) ?? new HashSet<Guid>(),
                    StringComparer.OrdinalIgnoreCase);
                store.QueryAll(files =>
                {
                    foreach (var file in files.Where(file => file?.AchievementOverrides != null))
                    {
                        foreach (var key in file.AchievementOverrides.Values
                                     .SelectMany(entry => AchievementTagHelper.GetComponents(entry?.Tags))
                                     .Where(gamesByKey.ContainsKey))
                        {
                            gamesByKey[key].Add(file.PlayniteGameId);
                        }
                    }

                    return 0;
                });

                foreach (var gameId in gamesByKey.Values.SelectMany(ids => ids).Where(id => id != Guid.Empty).Distinct().ToList())
                {
                    var demoted = removed.Where(definition => gamesByKey[definition.Key].Contains(gameId)).ToList();
                    store.Update(
                        gameId,
                        customData =>
                        {
                            var own = customData.AchievementTags ?? new List<AchievementTagDefinition>();
                            own.AddRange(demoted
                                .Where(definition => own.All(existing => !string.Equals(existing.Key, definition.Key, StringComparison.OrdinalIgnoreCase)))
                                .Select(definition => definition.Clone()));
                            customData.AchievementTags = own.Count > 0 ? own : null;
                        },
                        affectsSummaryData: false);
                }

                _logger?.Info($"[Tags] Moved {removed.Count} deleted global tag(s) into {gamesByKey.Values.SelectMany(ids => ids).Distinct().Count()} game(s).");
            }
            catch (Exception ex)
            {
                _logger?.Warn(ex, "[Tags] Moving deleted global tags into their games failed.");
            }
        }

        // Cheap and synchronous: only drops the game's cached tag list, so names and colors re-read it.
        private void GameCustomDataStore_CustomDataChangedForTags(object sender, GameCustomDataChangedEventArgs e)
        {
            if (e != null)
            {
                AchievementTagRegistry.InvalidateGame(e.PlayniteGameId);
            }
        }

        /// <summary>
        /// Applies the auto capstone text templates in the background when they differ from the
        /// ones last applied: at startup, which is how a language change reaches existing
        /// capstones, and after each settings save, which is how a template edit does. Capstones
        /// whose text was edited keep it.
        /// </summary>
        private void StartAutoCapstoneTextApply()
        {
            var service = _autoCapstoneTextService;
            if (service == null || !AutoCapstoneTextService.NeedsApply(_settingsViewModel?.Settings?.Persisted))
            {
                return;
            }

            var dispatcher = Application.Current?.Dispatcher;
            _ = Task.Run(() =>
            {
                try
                {
                    var signature = service.Apply();
                    dispatcher?.BeginInvoke(new Action(() => RecordAutoCapstoneTextApplied(signature)));
                }
                catch (Exception ex)
                {
                    _logger?.Error(ex, "Failed to apply auto capstone text templates.");
                }
            });
        }

        /// <summary>
        /// Restores, in the background, the mark on auto capstones an editor save before 4.3.2
        /// cleared; a no-op once none lacks it. See <see cref="AutoCapstoneMarkerRepair"/>.
        /// </summary>
        private void StartAutoCapstoneMarkerRepair()
        {
            var maintainer = _autoCapstoneMaintainer;
            if (maintainer == null)
            {
                return;
            }

            _ = Task.Run(() =>
            {
                try
                {
                    maintainer.RepairLostMarkers();
                }
                catch (Exception ex)
                {
                    _logger?.Error(ex, "Failed to repair auto capstone marks.");
                }
            });
        }

        /// <summary>
        /// Quietly re-maintains every auto capstone in the background when the tags the settings
        /// give capstones differ from the ones last applied: after each settings save, which is
        /// how a change to the lists reaches existing capstones, and at startup for a save whose
        /// sweep did not finish. The tags of a capstone's own achievements are re-read with them.
        /// </summary>
        private void StartAutoCapstoneTagsApply()
        {
            var maintainer = _autoCapstoneMaintainer;
            var persisted = _settingsViewModel?.Settings?.Persisted;
            if (maintainer == null || !AutoCapstoneTagRule.NeedsApply(persisted))
            {
                return;
            }

            var signature = AutoCapstoneTagRule.Signature(persisted);
            var dispatcher = Application.Current?.Dispatcher;
            _ = Task.Run(() =>
            {
                try
                {
                    maintainer.MaintainAll();
                    dispatcher?.BeginInvoke(new Action(() => _settingsViewModel?.UpdatePersistedIncludingEditSnapshot(
                        settings => settings.AutoCapstoneAppliedTags = signature)));
                }
                catch (Exception ex)
                {
                    _logger?.Error(ex, "Failed to apply auto capstone tags.");
                }
            });
        }

        /// <summary>
        /// Moves the preset folders and the game data baselines into the library folder and
        /// removes folders left empty; a no-op once done. See <see cref="Services.Library.LibraryFolderMigration"/>.
        /// </summary>
        private void MigrateLibraryFolders(string pluginUserDataPath)
        {
            try
            {
                var result = Services.Library.LibraryFolderMigration.Run(
                    pluginUserDataPath,
                    (ex, message) => _logger?.Warn(ex, "[Library] " + message));
                if (!result.HasChanges)
                {
                    return;
                }

                foreach (var group in result.Moved.GroupBy(move => System.IO.Path.GetDirectoryName(move.From), StringComparer.OrdinalIgnoreCase))
                {
                    _logger?.Info($"[Library] Moved {group.Count()} file(s) from {group.Key} to {System.IO.Path.GetDirectoryName(group.First().To)}.");
                }

                foreach (var renamed in result.Renamed)
                {
                    _logger?.Info($"[Library] Kept both copies of {renamed.From}: the moved file is {renamed.To}.");
                }

                if (result.RewrittenItems > 0 || result.RewrittenBaselines > 0)
                {
                    _logger?.Info($"[Library] Pointed {result.RewrittenItems} library item(s) and {result.RewrittenBaselines} game data baseline(s) at the moved files.");
                }

                if (result.Failed > 0)
                {
                    _logger?.Warn($"[Library] {result.Failed} file(s) could not be moved into the library; the next startup tries again.");
                }

                if (result.DeletedRetiredInstalls)
                {
                    _logger?.Info("[Library] Deleted the retired installed.migrated.json.");
                }

                if (result.RemovedFolders.Count > 0)
                {
                    _logger?.Info($"[Library] Removed empty folder(s): {string.Join(", ", result.RemovedFolders)}.");
                }
            }
            catch (Exception ex)
            {
                _logger?.Warn(ex, "[Library] Failed moving the preset folders into the library; the next startup tries again.");
            }
        }

        /// <summary>
        /// Indexes the preset folders into the library, off the UI thread, at every startup. The
        /// first run after an update from a version before the library also brings what
        /// installed.json records into it, then retires that file.
        /// </summary>
        private void StartLibraryMigration()
        {
            Services.Library.LibraryStore store;
            Services.Workshop.WorkshopIdentityStore identity;
            Services.Library.GameLinkStore gameLinks;
            try
            {
                store = LibraryStore;
                identity = WorkshopIdentityStore;
                gameLinks = GameLinkStore;
            }
            catch (Exception ex)
            {
                _logger?.Warn(ex, "Failed opening the customization library.");
                return;
            }

            _ = Task.Run(() =>
            {
                try
                {
                    var plan = Services.Library.LibraryMigration.Run(store, identity);
                    if (plan.CreatedIndex || plan.Steps.Count > 0)
                    {
                        _logger?.Info($"[Library] Indexed the preset folders; {plan.Steps.Count} Workshop install change(s) brought into the library.");
                    }

                    var linked = Services.Library.LibraryMigration.LinkGameDataInstalls(plan, gameLinks);
                    if (linked > 0)
                    {
                        _logger?.Info($"[Library] Linked {linked} game(s) to the Workshop game data installed on them.");
                    }

                    // Game data is recorded on the games: what the old library items knew moves into their links.
                    var moved = Services.Library.LibraryMigration.MoveGameDataItemsToLinks(store.TakeLegacyGameDataItems(), gameLinks);
                    if (moved > 0)
                    {
                        _logger?.Info($"[Library] Moved the names of {moved} game data record(s) out of the library index.");
                    }

                    // Everything installed.json recorded is in the library now; it is read no more.
                    if (identity.RetireLegacyInstalls())
                    {
                        _logger?.Info("[Library] Retired installed.json; the library holds its installs.");
                    }
                }
                catch (Exception ex)
                {
                    _logger?.Warn(ex, "Failed bringing Workshop installs into the customization library.");
                }
            });
        }

        /// <summary>
        /// Remembers a template the user set, in the live settings and any open edit snapshot, so
        /// capstone text written with it still reads as default after a Cancel or a later change.
        /// </summary>
        public void RecordAutoCapstoneTemplate(string template)
        {
            _settingsViewModel?.UpdatePersistedIncludingEditSnapshot(
                settings => AutoCapstoneText.RecordInHistory(settings, template));
        }

        /// <summary>
        /// Records the templates now applied, and a template the user set, in both the live
        /// settings and any open edit snapshot, since the text they wrote stays either way.
        /// </summary>
        private void RecordAutoCapstoneTextApplied(string signature)
        {
            _settingsViewModel?.UpdatePersistedIncludingEditSnapshot(settings =>
            {
                settings.AutoCapstoneAppliedTemplates = signature;
                foreach (var field in AutoCapstoneText.Fields)
                {
                    AutoCapstoneText.RecordInHistory(settings, AutoCapstoneText.GetStored(settings, field));
                }
            });

            if (_settingsViewModel?.IsEditSessionActive != true)
            {
                PersistSettingsForUi();
            }
        }

        private void PersistedSettings_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e == null)
            {
                return;
            }

            if (e.PropertyName == nameof(PersistedSettings.EnablePeriodicUpdates) ||
                e.PropertyName == nameof(PersistedSettings.PeriodicUpdateHours) ||
                e.PropertyName == nameof(PersistedSettings.EnableFriendsPeriodicUpdates) ||
                e.PropertyName == nameof(PersistedSettings.FriendsPeriodicUpdateHours) ||
                e.PropertyName == nameof(PersistedSettings.EnableFriendsFeatures))
            {
                RestartBackgroundUpdater();
            }

            if (e.PropertyName == nameof(PersistedSettings.EnableInGamePolling) ||
                e.PropertyName == nameof(PersistedSettings.InGamePollIntervalSeconds) ||
                e.PropertyName == nameof(PersistedSettings.InGamePollRefreshFriends) ||
                e.PropertyName == nameof(PersistedSettings.InGameFriendRefreshMultiplier) ||
                e.PropertyName == nameof(PersistedSettings.InGameFriendBatchSize))
            {
                ReconfigureInGameMonitor();
            }

            if (e.PropertyName == nameof(PersistedSettings.EnableAutoCapstoneGeneration) &&
                _settingsViewModel?.Settings?.Persisted?.EnableAutoCapstoneGeneration == true)
            {
                OfferAutoCapstonesForExistingGames();
            }

            if (RarityAppearanceHelper.IsAppearanceSettingPropertyName(e.PropertyName))
            {
                RarityAppearanceHelper.ApplyBadgeApplicationResources(
                    _settingsViewModel?.Settings?.Persisted);
            }

            if (e.PropertyName == nameof(PersistedSettings.RoundRarityPercentages))
            {
                AchievementRarityResolver.RoundDisplayPercentages =
                    _settingsViewModel?.Settings?.Persisted?.RoundRarityPercentages ?? false;
            }

            if (e.PropertyName == nameof(PersistedSettings.GlobalLanguage))
            {
                FormattingCulture.Refresh();
            }

            if (e.PropertyName == nameof(PersistedSettings.EnableAchievementHotkeys) ||
                e.PropertyName == nameof(PersistedSettings.EnableGlobalAchievementHotkeys) ||
                e.PropertyName == nameof(PersistedSettings.ViewAchievementsHotkey) ||
                e.PropertyName == nameof(PersistedSettings.ManageAchievementsHotkey) ||
                e.PropertyName == nameof(PersistedSettings.OverviewHotkey))
            {
                _achievementHotkeyService?.RefreshConfiguration();
            }

            if (ShouldInvalidateFriendDataForSetting(e.PropertyName))
            {
                _themeIntegrationService?.ReloadFriendThemeData();
            }

            if (e.PropertyName == nameof(PersistedSettings.IncludeHiddenGamesInSummaries))
            {
                _themeIntegrationService?.NotifyLibraryGamesChanged();
            }

            if (e.PropertyName == nameof(PersistedSettings.RefreshExclusionFilterPresetIds) ||
                e.PropertyName == nameof(PersistedSettings.SummaryExclusionFilterPresetIds))
            {
                _filterExclusionRules?.QueueAll();
            }

            InvalidateStartPageData("setting " + e.PropertyName);
            _tagSyncService?.HandlePersistedSettingsPropertyChanged(e);
        }

        // Runs when CancelEdit replaces the whole PersistedSettings instance. Every
        // per-property side effect above may have been reverted in one step without a
        // property change firing, so re-derive all of them against the new instance.
        private void OnPersistedSettingsInstanceChanged()
        {
            var persisted = _settingsViewModel?.Settings?.Persisted;

            RestartBackgroundUpdater();
            ReconfigureInGameMonitor();
            RarityAppearanceHelper.ApplyBadgeApplicationResources(persisted);
            AchievementRarityResolver.RoundDisplayPercentages = persisted?.RoundRarityPercentages ?? false;
            FormattingCulture.Refresh();
            _achievementHotkeyService?.RefreshConfiguration();
            _themeIntegrationService?.ReloadFriendThemeData();
            _themeIntegrationService?.NotifyLibraryGamesChanged();
            InvalidateStartPageData("settings replaced");
            _tagSyncService?.InitializeAndSubscribeTaggingSettings();
            _filterExclusionRules?.QueueAll();
        }

        private static bool ShouldInvalidateFriendDataForSetting(string propertyName)
        {
            return propertyName == nameof(PersistedSettings.ShowFriendSpoilers) ||
                   propertyName == nameof(PersistedSettings.FriendNameDisplayMode) ||
                   propertyName == nameof(PersistedSettings.Friends) ||
                   propertyName == nameof(PersistedSettings.FriendMergeGroups) ||
                   propertyName == nameof(PersistedSettings.ShowHiddenIcon) ||
                   propertyName == nameof(PersistedSettings.ShowHiddenTitle) ||
                   propertyName == nameof(PersistedSettings.ShowHiddenDescription) ||
                   propertyName == nameof(PersistedSettings.ShowHiddenSuffix) ||
                   propertyName == nameof(PersistedSettings.ShowLockedIcon) ||
                   propertyName == nameof(PersistedSettings.ShowLockedTitle) ||
                   propertyName == nameof(PersistedSettings.ShowLockedDescription) ||
                   propertyName == nameof(PersistedSettings.ShowHiddenTrophy) ||
                   propertyName == nameof(PersistedSettings.ShowHiddenPoints) ||
                   propertyName == nameof(PersistedSettings.ShowLockedTrophy) ||
                   propertyName == nameof(PersistedSettings.ShowLockedPoints) ||
                   propertyName == nameof(PersistedSettings.ShowHiddenRarity) ||
                   propertyName == nameof(PersistedSettings.ShowLockedRarity) ||
                   propertyName == nameof(PersistedSettings.UseSeparateLockedIconsWhenAvailable) ||
                   propertyName == nameof(PersistedSettings.LockedFallbackIconPath) ||
                   propertyName == nameof(PersistedSettings.HiddenFallbackIconPath);
        }

        private void RestartBackgroundUpdater()
        {
            try
            {
                _backgroundUpdates?.Stop();
                if (_applicationStarted)
                {
                    _backgroundUpdates?.Start();
                }
            }
            catch (Exception ex)
            {
                _logger?.Error(ex, "Failed to restart background updater.");
            }
        }

        private void ReconfigureInGameMonitor()
        {
            try
            {
                var running = _inGameMonitor?.RunningGames?.ToList() ?? new List<Game>();
                if (running.Count == 0)
                {
                    running = PlayniteApi?.Database?.Games?
                        .Where(game => game?.IsRunning == true)
                        .OrderByDescending(game => game.LastActivity)
                        .ToList() ?? new List<Game>();
                }

                _inGameMonitor?.Reconfigure();
                if (_applicationStarted)
                {
                    foreach (var game in running)
                    {
                        _inGameMonitor?.Start(game);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger?.Error(ex, "Failed to reconfigure in-game achievement monitor.");
            }
        }

        private void ReconfigureUnlockRecording()
        {
            try
            {
                if (!_applicationStarted || _unlockRecordings == null)
                {
                    return;
                }

                if (_settingsViewModel?.Settings?.Persisted?.EnableUnlockRecordings == true ||
                    ProviderRegistry.Settings<Providers.Local.LocalSettings>()?.EnableUnlockRecordings == true)
                {
                    var game = ResolveRecordingHandoffGame() ?? PlayniteApi?.Database?.Games?
                        .Where(candidate => candidate?.IsRunning == true)
                        .OrderByDescending(candidate => candidate.LastActivity)
                        .FirstOrDefault();
                    if (game != null)
                    {
                        _unlockRecordings.OnGameStarted(game);
                    }
                }
                else
                {
                    _unlockRecordings.OnGameStopped(null);
                }
            }
            catch (Exception ex)
            {
                ForkLog.Wrap(_logger)?.Debug(ex, "Failed to reconfigure unlock recording.");
            }
        }

        public override void OnApplicationStopped(OnApplicationStoppedEventArgs args)
        {
            _logger.Info("OnApplicationStopped called.");
            Services.ThemeMigration.Ps5TrophyProgressBridge.Stop();
            _applicationStarted = false;
            // A control bar edit in the last second before exit is still waiting on its save.
            Services.Showcase.ShowcaseControlBarStateStore.Instance.Flush();
            // Stop startup init if still running
            try
            {
                _eventSubscriptions.DisposeAll();

            }
            catch (Exception ex)
            {
                _logger?.Error(ex, "Error during application shutdown cleanup.");
            }

            _backgroundUpdates.Stop();
            try { _workshopUpdateChecker?.Stop(); } catch (Exception ex) { _logger?.Debug(ex, "Failed to stop the Workshop update checker"); }
            try { _filterExclusionRules?.Dispose(); } catch (Exception ex) { _logger?.Debug(ex, "Failed to dispose filterExclusionRules"); }
            try { _inGameMonitor?.Dispose(); } catch (Exception ex) { _logger?.Debug(ex, "Failed to dispose inGameMonitor"); }
            try { _toastNotifications?.Dispose(); } catch (Exception ex) { _logger?.Debug(ex, "Failed to dispose toastNotifications"); }
            try { _unlockRecordings?.Dispose(); } catch (Exception ex) { _logger?.Debug(ex, "Failed to dispose unlockRecordings"); }
            // After the recordings: a session in flight still reads the host's pid until then.
            SettingsSaved -= OnSettingsSavedForUnlockSounds;
            SettingsSaved -= OnSettingsSavedForAutoCapstoneText;
            SettingsSaved -= OnSettingsSavedForAchievementTags;
            SettingsSaved -= OnSettingsSavedForIconCacheJournal;
            try { _unlockSounds?.Dispose(); } catch (Exception ex) { _logger?.Debug(ex, "Failed to dispose unlockSounds"); }
            try { _captureLibraryService?.Dispose(); } catch (Exception ex) { _logger?.Debug(ex, "Failed to dispose captureLibraryService"); }
            try { _windowTracker?.Dispose(); } catch (Exception ex) { _logger?.Debug(ex, "Failed to dispose windowTracker"); }

            try { _achievementHotkeyService?.Dispose(); } catch (Exception ex) { _logger?.Debug(ex, "Failed to dispose achievementHotkeyService"); }
            try { _windowService?.Dispose(); } catch (Exception ex) { _logger?.Debug(ex, "Failed to dispose windowService"); }
            try { _rayTrackService?.Dispose(); } catch (Exception ex) { _logger?.Debug(ex, "Failed to dispose rayTrackService"); }
            try { _imageService?.Dispose(); } catch (Exception ex) { _logger?.Debug(ex, "Failed to dispose imageService"); }
            try { _diskImageService?.Dispose(); } catch (Exception ex) { _logger?.Debug(ex, "Failed to dispose diskImageService"); }
            try { _manualSourceRegistry?.Dispose(); } catch (Exception ex) { _logger?.Debug(ex, "Failed to dispose manualSourceRegistry"); }
            try { _fullscreenControllerNavigationService?.Dispose(); } catch (Exception ex) { _logger?.Debug(ex, "Failed to dispose fullscreenControllerNavigationService"); }
            try { _fullscreenWindowService?.Dispose(); } catch (Exception ex) { _logger?.Debug(ex, "Failed to dispose fullscreenWindowService"); }
            try { _themeIntegrationService?.Dispose(); } catch (Exception ex) { _logger?.Debug(ex, "Failed to dispose themeIntegrationService"); }
            DisposeStartPageViews();

            // Shutdown logging system
            try { AchievementNotificationDebugLog.Shutdown(); } catch (Exception ex) { System.Diagnostics.Trace.TraceError($"Failed to shutdown achievement notification debug logger: {ex}"); }
            try { PollingDebugLog.Configure(null, false); } catch (Exception ex) { System.Diagnostics.Trace.TraceError($"Failed to shutdown polling debug logger: {ex}"); }
            try { PluginLogger.Shutdown(); } catch (Exception ex) { System.Diagnostics.Trace.TraceError($"Failed to shutdown logger: {ex}"); }
        }

        // === Theme Integration ===

        public override void OnGameSelected(OnGameSelectedEventArgs args)
        {
            try
            {
                if (args.NewValue?.Count == 1)
                {
                    var game = args.NewValue[0];
                    if (game == null)
                    {
                        _themeIntegrationService?.RequestUpdate(null);
                        _themeIntegrationService?.NotifySelectionChanged(null);
                        _themeIntegrationService?.ClearSingleGameThemeProperties();
                        _settingsViewModel.Settings.SetSelectedGame(null);
                        return;
                    }

                    _themeIntegrationService?.NotifySelectionChanged(game.Id);
                    _settingsViewModel.Settings.SetSelectedGame(game);
                    _themeIntegrationService?.RequestUpdate(game.Id);
                }
                else
                {
                    // Clear theme data when no game or multiple games selected
                    _themeIntegrationService?.RequestUpdate(null);
                    _themeIntegrationService?.NotifySelectionChanged(null);
                    _themeIntegrationService?.ClearSingleGameThemeProperties();
                    _settingsViewModel.Settings.SetSelectedGame(null);
                }
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Error in OnGameSelected");
            }
        }

        public override void OnControllerButtonStateChanged(OnControllerButtonStateChangedArgs args)
        {
            try
            {
                if (_fullscreenControllerNavigationService?.TryHandleControllerButtonStateChanged(args) == true)
                {
                    return;
                }

                base.OnControllerButtonStateChanged(args);

                if (args?.Button == ControllerInput.B && args.State == ControllerInputState.Pressed)
                {
                    _fullscreenWindowService?.HandleControllerBackPressed();
                }
            }
            catch (Exception ex)
            {
                _logger?.Debug(ex, "Failed to handle controller button state change for fullscreen overlay.");
            }
        }

        internal void RequestThemeUpdate(Game gameContext)
        {
            _themeIntegrationService?.RequestUpdate(gameContext?.Id);
        }

        private void SubscribeDatabaseEventHandlers()
        {
            // Listen for game database changes to auto-refresh new entries and clean up removed games.
            PlayniteApi?.Database?.Games?.ItemCollectionChanged += Games_ItemCollectionChanged;
            _eventSubscriptions.Add(() => PlayniteApi?.Database?.Games?.ItemCollectionChanged -= Games_ItemCollectionChanged);

            // Invalidate the cached library projection when a game's Playnite-owned fields change
            // (playtime, last played, cover, icon, metadata) so the overview/start page rebuild
            // against fresh values instead of serving a stale cached snapshot.
            PlayniteApi?.Database?.Games?.ItemUpdated += Games_ItemUpdated;
            _eventSubscriptions.Add(() => PlayniteApi?.Database?.Games?.ItemUpdated -= Games_ItemUpdated);

            // A saved filter edited or deleted in Playnite changes which games the exclusion
            // rules match.
            PlayniteApi?.Database?.FilterPresets?.ItemUpdated += FilterPresets_ItemUpdated;
            _eventSubscriptions.Add(() => PlayniteApi?.Database?.FilterPresets?.ItemUpdated -= FilterPresets_ItemUpdated);
            PlayniteApi?.Database?.FilterPresets?.ItemCollectionChanged += FilterPresets_ItemCollectionChanged;
            _eventSubscriptions.Add(() => PlayniteApi?.Database?.FilterPresets?.ItemCollectionChanged -= FilterPresets_ItemCollectionChanged);

            // A plugin tag or feature renamed in Playnite keeps its new name in the settings.
            PlayniteApi?.Database?.Tags?.ItemUpdated += Tags_ItemUpdated;
            _eventSubscriptions.Add(() => PlayniteApi?.Database?.Tags?.ItemUpdated -= Tags_ItemUpdated);
            PlayniteApi?.Database?.Features?.ItemUpdated += Features_ItemUpdated;
            _eventSubscriptions.Add(() => PlayniteApi?.Database?.Features?.ItemUpdated -= Features_ItemUpdated);
        }

        private void Tags_ItemUpdated(object sender, ItemUpdatedEventArgs<Tag> e)
        {
            AdoptRenamedLibraryItems(false, e?.UpdatedItems?.Select(u => (u.NewData?.Id ?? Guid.Empty, u.NewData?.Name)));
        }

        private void Features_ItemUpdated(object sender, ItemUpdatedEventArgs<GameFeature> e)
        {
            AdoptRenamedLibraryItems(true, e?.UpdatedItems?.Select(u => (u.NewData?.Id ?? Guid.Empty, u.NewData?.Name)));
        }

        private void AdoptRenamedLibraryItems(bool features, IEnumerable<(Guid Id, string Name)> renamed)
        {
            try
            {
                var viewModel = _settingsViewModel;
                if (viewModel == null || renamed == null)
                {
                    return;
                }

                _tagSyncService?.AdoptRenamedItems(features, renamed.ToList(), viewModel.UpdatePersistedAndSave);
            }
            catch (Exception ex)
            {
                _logger?.Warn(ex, "Failed to take on a renamed Playnite tag or feature.");
            }
        }

        private void FilterPresets_ItemUpdated(object sender, ItemUpdatedEventArgs<FilterPreset> e)
        {
            if (_filterExclusionRules?.HasRules == true)
            {
                _filterExclusionRules.QueueAll();
            }
        }

        private void FilterPresets_ItemCollectionChanged(object sender, ItemCollectionChangedEventArgs<FilterPreset> e)
        {
            if (_filterExclusionRules?.HasRules == true)
            {
                _filterExclusionRules.QueueAll();
            }
        }

        private void SubscribePluginEventHandlers()
        {
            // A pin added needs a row the cached snapshot never read, so that edit has to drop
            // the cache. Pins raise no settings PropertyChanged, which is why this listens to the
            // showcase's own change event instead.
            _achievementPinKeys = Services.Overview.OverviewDataSnapshot.PinKeys(Settings?.Persisted?.Showcase);
            ShowcaseConfigurationEvents.Changed += OnShowcaseConfigurationChanged;
            _eventSubscriptions.Add(() => ShowcaseConfigurationEvents.Changed -= OnShowcaseConfigurationChanged);

            _refreshService.GameRefreshed += OnAchievementGameRefreshed;
            _eventSubscriptions.Add(() => _refreshService.GameRefreshed -= OnAchievementGameRefreshed);

            // The database's capture index follows the capture folders, each game's refreshes and
            // its custom data (a renamed achievement matches other files), so the resolved views
            // carry capture paths.
            if (_captureLibraryService != null && _cacheManager is Services.Cache.CacheManager captureCache)
            {
                _captureIndexSync = new Services.Captures.CaptureIndexSync(
                    _captureLibraryService,
                    captureCache,
                    gameId => _achievementDataService?.GetGameAchievementData(gameId),
                    _logger);
                Action<Guid> indexGame = _captureIndexSync.QueueGame;
                _refreshService.GameRefreshed += indexGame;
                EventHandler<GameCustomDataChangedEventArgs> indexCustomData = (sender, e) => _captureIndexSync.QueueGame(e?.PlayniteGameId ?? Guid.Empty);
                if (_gameCustomDataStore != null)
                {
                    _gameCustomDataStore.CustomDataChanged += indexCustomData;
                }

                _eventSubscriptions.Add(() =>
                {
                    _refreshService.GameRefreshed -= indexGame;
                    if (_gameCustomDataStore != null)
                    {
                        _gameCustomDataStore.CustomDataChanged -= indexCustomData;
                    }

                    _captureIndexSync.Dispose();
                });
                _ = _captureIndexSync.SyncAllAsync();
            }
            if (_customProviderStore != null)
            {
                _customProviderStore.Changed += CustomProviderStore_Changed;
                _eventSubscriptions.Add(() => _customProviderStore.Changed -= CustomProviderStore_Changed);
            }
            _inGameMonitor.ProgressApplied += OnAchievementGameRefreshed;
            _eventSubscriptions.Add(() => _inGameMonitor.ProgressApplied -= OnAchievementGameRefreshed);

            try
            {
                if (_gameCustomDataStore != null)
                {
                    _gameCustomDataStore.CustomDataChanged += GameCustomDataStore_CustomDataChangedForTags;
                    _gameCustomDataStore.CustomDataChanged += GameCustomDataStore_CustomDataChanged;
                    _gameCustomDataStore.CustomDataWritten += GameCustomDataStore_CustomDataWrittenForCaptures;
                    _gameCustomDataStore.CustomDataWritten += GameCustomDataStore_CustomDataWrittenForLinkedFile;
                    _eventSubscriptions.Add(() =>
                    {
                        _gameCustomDataStore.CustomDataWritten -= GameCustomDataStore_CustomDataWrittenForLinkedFile;
                        _gameCustomDataStore.CustomDataWritten -= GameCustomDataStore_CustomDataWrittenForCaptures;
                        _gameCustomDataStore.CustomDataChanged -= GameCustomDataStore_CustomDataChanged;
                        _gameCustomDataStore.CustomDataChanged -= GameCustomDataStore_CustomDataChangedForTags;
                        lock (_customDataChangeSync)
                        {
                            _customDataChangeTimer?.Dispose();
                            _customDataChangeTimer = null;
                            _pendingCustomDataChangeIds.Clear();
                        }
                    });
                }

                // Subscribes through the settings wrapper: CancelEdit replaces the whole
                // PersistedSettings instance, and a direct subscription would be left on
                // the orphan, silently stopping every settings-driven side effect below
                // for the rest of the session.
                var settings = _settingsViewModel?.Settings;
                if (settings != null)
                {
                    var subscription = new PersistedSettingsSubscription(
                        settings,
                        PersistedSettings_PropertyChanged,
                        OnPersistedSettingsInstanceChanged);
                    _eventSubscriptions.Add(() => subscription.Dispose());
                }

                _eventSubscriptions.Add(() => _tagSyncService?.DetachTaggingSettingsSubscription());
            }
            catch (Exception ex)
            {
                _logger?.Debug(ex, "Failed to subscribe to persisted settings changes.");
            }
        }

        // Coalesces bursts of custom-data changes (e.g. checkbox toggles in the Manage
        // Achievements window) so tag sync, theme rebuilds, and start-page invalidation
        // run once per burst instead of once per edit. Cache invalidation subscribers
        // stay on the synchronous CustomDataChanged event; only these side effects are
        // deferred.
        private static readonly TimeSpan CustomDataChangeCoalesceDelay = TimeSpan.FromMilliseconds(400);
        private readonly object _customDataChangeSync = new object();

        // Value is whether any change coalesced into this burst could move a library rollup. A
        // burst that cannot - category order, art and membership, goal reordering - still has to
        // repaint the game's own theme surface, but nothing library-wide reads it, so the tag
        // sync, the start page and the whole-library theme lists are left alone.
        private readonly Dictionary<Guid, bool> _pendingCustomDataChangeIds = new Dictionary<Guid, bool>();
        private Timer _customDataChangeTimer;

        /// <summary>
        /// Each game with its own capture folder, by game name, as the capture library reads it:
        /// captures are named after the game, so the library matches folders by name.
        /// </summary>
        private IReadOnlyDictionary<string, string> ReadGameCaptureDirectories()
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var directories = _gameCustomDataStore?.QueryAll(
                rows => rows
                    .Where(data => data?.PlayniteGameId != Guid.Empty &&
                                   !string.IsNullOrWhiteSpace(data?.CaptureOverride?.CaptureDirectory))
                    .Select(data => new KeyValuePair<Guid, string>(data.PlayniteGameId, data.CaptureOverride.CaptureDirectory))
                    .ToList());
            foreach (var pair in directories ?? new List<KeyValuePair<Guid, string>>())
            {
                var name = PlayniteApi?.Database?.Games?.Get(pair.Key)?.Name;
                if (!string.IsNullOrWhiteSpace(name))
                {
                    result[name] = pair.Value;
                }
            }

            return result;
        }

        private void GameCustomDataStore_CustomDataWrittenForCaptures(object sender, GameCustomDataWrittenEventArgs e)
        {
            // Only a change to a game's own capture folder moves where its captures are read from.
            if (e != null && !string.Equals(
                    e.Previous?.CaptureOverride?.CaptureDirectory,
                    e.Persisted?.CaptureOverride?.CaptureDirectory,
                    StringComparison.OrdinalIgnoreCase))
            {
                _captureLibraryService?.RefreshGameDirectories();
            }
        }

        private void GameCustomDataStore_CustomDataWrittenForLinkedFile(object sender, GameCustomDataWrittenEventArgs e)
        {
            // A running game picks up a linked, moved or remapped file at once. Read status is
            // written after every read, so only the path and the mapping count as a change.
            if (e == null || _inGameMonitor?.IsMonitoring(e.PlayniteGameId) != true)
            {
                return;
            }

            var before = e.Previous?.LinkedFile;
            var after = e.Persisted?.LinkedFile;
            var samePath = string.Equals(before?.FilePath, after?.FilePath, StringComparison.OrdinalIgnoreCase);
            var sameMapping = string.Equals(
                Newtonsoft.Json.JsonConvert.SerializeObject(before?.Schema),
                Newtonsoft.Json.JsonConvert.SerializeObject(after?.Schema),
                StringComparison.Ordinal);
            if (!samePath || !sameMapping)
            {
                _inGameMonitor.Reconfigure();
            }
        }

        private void GameCustomDataStore_CustomDataChanged(object sender, GameCustomDataChangedEventArgs e)
        {
            if (e == null || e.PlayniteGameId == Guid.Empty)
            {
                return;
            }

            lock (_customDataChangeSync)
            {
                _pendingCustomDataChangeIds.TryGetValue(e.PlayniteGameId, out var pendingAffectsSummaryData);
                _pendingCustomDataChangeIds[e.PlayniteGameId] = pendingAffectsSummaryData || e.AffectsSummaryData;
                if (_customDataChangeTimer == null)
                {
                    _customDataChangeTimer = new Timer(
                        _ => FlushPendingCustomDataChanges(),
                        null,
                        CustomDataChangeCoalesceDelay,
                        Timeout.InfiniteTimeSpan);
                }
                else
                {
                    _customDataChangeTimer.Change(CustomDataChangeCoalesceDelay, Timeout.InfiniteTimeSpan);
                }
            }
        }

        private void FlushPendingCustomDataChanges()
        {
            List<KeyValuePair<Guid, bool>> pending;
            lock (_customDataChangeSync)
            {
                pending = _pendingCustomDataChangeIds.ToList();
                _pendingCustomDataChangeIds.Clear();
            }

            foreach (var change in pending)
            {
                HandleCustomDataChanged(change.Key, change.Value);
            }
        }

        private CustomProviderVisuals ResolveCustomProviderVisuals(string customProviderId)
        {
            return _customProviderStore != null && _customProviderStore.TryGet(customProviderId, out var definition)
                ? new CustomProviderVisuals(
                    definition.Name,
                    definition.ColorHex,
                    hasIcon: !string.IsNullOrWhiteSpace(definition.IconPathData))
                : null;
        }

        // A definition edit changes how every assigned game resolves its provider name, icon and
        // color. The converter's tinted-icon cache is cleared first, then each assigned game
        // re-projects through the same CustomDataChanged path an assignment change uses. A
        // deletion clears the assignments instead, which raises the same event through the write.
        private void CustomProviderStore_Changed(object sender, Services.CustomProviders.CustomProviderChangedEventArgs e)
        {
            if (e == null || string.IsNullOrWhiteSpace(e.Id) || _gameCustomDataStore == null)
            {
                return;
            }

            try
            {
                Views.Converters.ProviderIconConverter.Invalidate("GeoCustom:" + e.Id + "|");

                // Only the ids are wanted, so this reads the cached records instead of the
                // deep-cloned copy LoadAll returns -- which would copy every customized game in
                // the library to select a handful of Guids.
                var affectedGameIds = _gameCustomDataStore.QueryAll(
                    rows => rows
                        .Where(data => data != null &&
                                       data.PlayniteGameId != Guid.Empty &&
                                       string.Equals(
                                           data.CustomProviderId,
                                           e.Id,
                                           StringComparison.OrdinalIgnoreCase))
                        .Select(data => data.PlayniteGameId)
                        .ToList());

                foreach (var gameId in affectedGameIds)
                {
                    if (e.Deleted)
                    {
                        _gameCustomDataStore.Update(gameId, data => data.CustomProviderId = null);
                    }
                    else
                    {
                        _gameCustomDataStore.NotifyChanged(gameId);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger?.Warn(ex, $"Failed propagating custom provider change for id={e.Id}.");
            }
        }

        private void HandleCustomDataChanged(Guid gameId, bool affectsSummaryData)
        {
            // Runs on a pool thread 400ms after the last edit in a burst. Uninstrumented until
            // now, which made everything it fans out into invisible in a log.
            using (var scope = Common.PerfScope.Start(_logger, "Plugin.HandleCustomDataChanged", thresholdMs: 10))
            {
                scope?.SetContext("affectsSummary=" + affectsSummaryData);
                HandleCustomDataChangedCore(gameId, affectsSummaryData);
            }
        }

        private void HandleCustomDataChangedCore(Guid gameId, bool affectsSummaryData)
        {
            if (_tagSyncService?.AnySyncEnabled == true)
            {
                // Any custom-data change at all, not just a summary-affecting one: completion
                // only moves with the summary data, but the Customized tag reports whether the
                // game carries customization of any kind, which a rename or a note moves while
                // leaving every count alone. Those get the narrow sync, which skips the
                // achievement load a full evaluation needs.
                using (Common.PerfScope.Start(_logger, "Plugin.CustomDataChanged.QueueTagSync", thresholdMs: 10))
                {
                    QueueTagSync(gameId, fullEvaluation: affectsSummaryData);
                }
            }

            try
            {
                // The game's own theme surface still repaints - a category edit is visible there -
                // but the whole-library theme lists are rebuilt only when something they read moved.
                using (var scope = Common.PerfScope.Start(_logger, "Plugin.CustomDataChanged.ThemeNotify", thresholdMs: 10))
                {
                    scope?.SetContext("refreshLibraryState=" + affectsSummaryData);
                    _themeIntegrationService?.NotifyCustomDataChanged(gameId, refreshLibraryState: affectsSummaryData);
                }
            }
            catch (Exception ex)
            {
                _logger?.Debug(ex, $"Failed to refresh theme state after custom-data change for gameId={gameId}.");
            }

            if (affectsSummaryData)
            {
                InvalidateStartPageData("custom data " + gameId);
            }
        }

        // A capstone write is a SQLite save, and a theme button click arrives on the UI thread, so
        // this hands off rather than blocking. The write raises CustomDataChanged, which is what
        // rebuilds the theme's achievement lists and repaints the toggled row.
        private void ToggleAchievementCapstoneFromTheme(AchievementMarkerTarget target)
        {
            _ = ToggleAchievementCapstoneFromThemeAsync(target);
        }

        private async Task ToggleAchievementCapstoneFromThemeAsync(AchievementMarkerTarget target)
        {
            try
            {
                var result = await _achievementMarkerToggle.ToggleCapstoneAsync(target);
                if (result.Attempted && !result.Success)
                {
                    _logger?.Error(
                        $"Theme capstone toggle failed for gameId={target.GameId}, apiName='{target.ApiName}': {result.ErrorMessage}");
                }
            }
            catch (Exception ex)
            {
                _logger?.Error(ex, $"Theme capstone toggle failed for gameId={target.GameId}.");
            }
        }

        /// <param name="fullEvaluation">
        /// False when the change can only have moved the Customized tag, which is reconciled
        /// without loading the game's achievement data. A refresh defaults to a full evaluation.
        /// </param>
        private void QueueTagSync(Guid gameId, bool fullEvaluation = true)
        {
            if (gameId == Guid.Empty)
            {
                return;
            }

            var tagSyncService = _tagSyncService;
            if (tagSyncService == null)
            {
                return;
            }

            // Accumulate ids and let a single drainer sync them in batches. Ids that
            // arrive while a batch is running (e.g. per-game refresh events during a
            // large scan) are picked up by the next batch, so the Playnite database
            // sees a few batched writes instead of one write per game.
            lock (_tagSyncGate)
            {
                if (fullEvaluation)
                {
                    // A full sync covers the customization tag too, so it supersedes a narrow one
                    // already queued for the same game.
                    _pendingTagSyncIds.Add(gameId);
                    _pendingCustomizationTagSyncIds.Remove(gameId);
                }
                else if (!_pendingTagSyncIds.Contains(gameId))
                {
                    _pendingCustomizationTagSyncIds.Add(gameId);
                }

                if (_tagSyncDrainRunning)
                {
                    return;
                }

                _tagSyncDrainRunning = true;
            }

            _ = Task.Run(() => DrainPendingTagSyncs(tagSyncService));
        }

        private void DrainPendingTagSyncs(TagSyncService tagSyncService)
        {
            while (true)
            {
                List<Guid> batch;
                List<Guid> customizationBatch;
                lock (_tagSyncGate)
                {
                    if (_pendingTagSyncIds.Count == 0 && _pendingCustomizationTagSyncIds.Count == 0)
                    {
                        _tagSyncDrainRunning = false;
                        return;
                    }

                    batch = _pendingTagSyncIds.ToList();
                    _pendingTagSyncIds.Clear();
                    customizationBatch = _pendingCustomizationTagSyncIds.ToList();
                    _pendingCustomizationTagSyncIds.Clear();
                }

                try
                {
                    // These write to the Playnite database, which makes Playnite re-render its
                    // own library view and fire ItemUpdated back at this plugin.
                    if (batch.Count > 0)
                    {
                        using (var scope = Common.PerfScope.Start(_logger, "TagSync.SyncTags", thresholdMs: 10))
                        {
                            scope?.SetContext("games=" + batch.Count);
                            tagSyncService.SyncTagsForGames(batch);
                        }
                    }

                    if (customizationBatch.Count > 0)
                    {
                        using (var scope = Common.PerfScope.Start(_logger, "TagSync.SyncCustomizationTags", thresholdMs: 10))
                        {
                            scope?.SetContext("games=" + customizationBatch.Count);
                            tagSyncService.SyncCustomizationTagsForGames(customizationBatch);
                        }
                    }
                }
                catch (Exception ex)
                {
                    _logger?.Debug(
                        ex,
                        $"Failed queued tag sync for {batch.Count + customizationBatch.Count} game(s).");
                }
            }
        }

        private void OnAchievementGameRefreshed(Guid gameId)
        {
            // The in-game monitor's periodic refresh is a poll, not a change: it reports what it
            // finds through ProgressApplied, which lands here again once the refresh is over.
            if (_tagSyncService?.AnySyncEnabled == true && _inGameMonitor?.IsFallbackRefreshing(gameId) != true)
            {
                // Queued off-thread into the batched tag-sync drainer so the Playnite DB
                // write (and its ItemUpdated fan-out) does not run inside the provider's
                // per-game refresh loop.
                QueueTagSync(gameId);
            }

            // Fires per saved game during a bulk refresh (and per in-game unlock via the
            // monitor). Coalesced: the end-of-run scoped CacheInvalidated invalidates once
            // regardless, and mid-run start-page freshness comes from the overview's
            // published snapshots when one is open.
            ScheduleStartPageInvalidate("game saved " + gameId);
        }

        private void HandleRefreshAuthNotifications(RebuildPayload payload)
        {
            if (payload == null)
                return;

            // This refresh ran, so an earlier could-not-run notice no longer describes it.
            _notifications?.ClearRefreshNotice();

            if (payload.FailedProviderKeys?.Count > 0)
            {
                _notifications?.ShowProviderAuthFailed(payload.FailedProviderKeys);
            }
            else if (!payload.AuthRequired)
            {
                // Only the providers this refresh actually spoke to; clearing every known provider
                // would drop a warning raised by a refresh of some other provider's game.
                _notifications?.ClearProviderAuthNotifications(payload.ExecutedProviderKeys);
            }
        }

        public override Control GetGameViewControl(GetGameViewControlArgs args)
        {
            EnsureAchievementResourcesLoaded();
            return _themeControlRegistry.TryCreate(args.Name, out var control) ? control : null;
        }

        // Showcase profile links: the providers own each platform's profile address and know the
        // signed-in user's name from their settings.
        private string BuildProviderProfileUrl(string providerKey, string user)
        {
            return _providerRegistry != null &&
                   _providerRegistry.TryGetProvider(providerKey, out var provider) &&
                   provider is IProfileLinkProvider links
                ? links.BuildProfileUrl(user)
                : null;
        }

        private IReadOnlyList<KeyValuePair<string, string>> ReadCurrentUserProfileNames()
        {
            var result = new List<KeyValuePair<string, string>>();
            foreach (var provider in _providerRegistry?.GetAllProviders() ?? Array.Empty<IDataProvider>())
            {
                if (provider is IProfileLinkProvider links &&
                    _providerRegistry.IsProviderEnabled(provider.ProviderKey))
                {
                    var name = links.GetCurrentUserProfileName();
                    if (!string.IsNullOrWhiteSpace(name))
                    {
                        result.Add(new KeyValuePair<string, string>(provider.ProviderKey, name.Trim()));
                    }
                }
            }

            return result;
        }

        /// <summary>
        /// Rebuilds the start page's snapshots when the showcase gains an achievement pin, so the
        /// next build reads it. An Unlock Next widget reads its pool itself when projected.
        /// </summary>
        private void OnShowcaseConfigurationChanged(object sender, EventArgs e)
        {
            var pinKeys = Services.Overview.OverviewDataSnapshot.PinKeys(Settings?.Persisted?.Showcase);
            var pinAdded = !pinKeys.IsSubsetOf(_achievementPinKeys);
            _achievementPinKeys = pinKeys;
            if (pinAdded)
            {
                ScheduleStartPageInvalidate("pin added");
            }
        }

        // === Game selection wiring ===

        private void Games_ItemCollectionChanged(object sender, ItemCollectionChangedEventArgs<Game> e)
        {
            _logger.Info("Games_ItemCollectionChanged triggered.");

            // Games added/removed change what the start page and the theme state show.
            ScheduleStartPageInvalidate("games added or removed");
            _themeIntegrationService?.NotifyLibraryGamesChanged();

            if (e == null)
            {
                return;
            }

            var addedItems = e.AddedItems;
            if (addedItems != null)
            {
                // Refreshed from OnLibraryUpdated, after the import's metadata download.
                lock (_pendingNewGamesGate)
                {
                    foreach (var game in addedItems)
                    {
                        if (game != null && game.Id != Guid.Empty)
                        {
                            _pendingNewGameIds.Add(game.Id);
                        }
                    }
                }
            }

            var removedItems = e.RemovedItems;
            if (removedItems != null)
            {
                foreach (var game in removedItems)
                {
                    if (game == null)
                    {
                        continue;
                    }

                    lock (_newGameAutoRefreshSync)
                    {
                        _deferredNewGameRefreshIds.Remove(game.Id);
                    }

                    // Read before the cleanup below deletes it, so a re-added game gets it back.
                    LocalSavesProvider.ArchiveRemovedGame(game, () => _cacheManager.LoadGameData(game.Id.ToString()));
                    _ = TriggerRemovedGameCleanupAsync(game);
                }
            }

            // After the removals, so a game swapped for its replacement in one change is found.
            foreach (var game in addedItems ?? new List<Game>())
            {
                LocalSavesProvider.RestoreRemovedGame(game);
            }
        }

        internal void LogRemovedGameFailure(Exception ex, string name)
        {
            _logger.Error(ex, $"Failed to keep or restore the Local data of '{name}'.");
        }

        public override void OnLibraryUpdated(OnLibraryUpdatedEventArgs args)
        {
            List<Guid> addedGameIds;
            lock (_pendingNewGamesGate)
            {
                if (_pendingNewGameIds.Count == 0)
                {
                    return;
                }

                addedGameIds = _pendingNewGameIds.ToList();
                _pendingNewGameIds.Clear();
            }

            // Games removed before the update finished have nothing to refresh.
            var games = PlayniteApi?.Database?.Games;
            if (games != null)
            {
                addedGameIds = addedGameIds.Where(id => games.Get(id) != null).ToList();
            }

            if (addedGameIds.Count > 0)
            {
                _ = TriggerNewGamesRefreshAsync(addedGameIds);
            }
        }

        private void Games_ItemUpdated(object sender, ItemUpdatedEventArgs<Game> e)
        {
            // A game's Playnite-owned fields (playtime, last played, cover, icon, metadata) changed;
            // invalidate so the cached overview/start-page projection picks up fresh values.
            //
            // Per game, so the rebuild waits for the library to go quiet. Playnite raises this for
            // playtime ticks and for the plugin's own tag-sync writes, and the previous full
            // invalidation warmed immediately every time -- a whole-library rebuild that holds the
            // store's read connection for hundreds of milliseconds, behind which UI-thread reads
            // queue. The cache is still dropped either way, so an on-demand consumer never sees
            // stale values; only the precompute waits.
            //
            // But most of these updates move nothing the projection reads. Tag sync writes the
            // Playnite database once per edited game, Playnite raises this back at us for that
            // write, and the projection was then discarded for a change to Tags -- a field it
            // does not project. So every custom-data edit threw away a whole-library projection
            // a second time, on top of the one its own store event caused, and that projection
            // was measured at ~1.5s to rebuild for 500 games.
            //
            // The exclusion rules come first and look at every update: a saved filter can match
            // on any field, tags and completion status included.
            if (_filterExclusionRules?.HasRules == true && e?.UpdatedItems != null)
            {
                _filterExclusionRules.QueueGames(e.UpdatedItems
                    .Where(update => update?.NewData != null)
                    .Select(update => update.NewData.Id));
            }

            if (!UpdateAffectsProjection(e))
            {
                return;
            }

            ScheduleStartPageInvalidate("games updated");
            _themeIntegrationService?.NotifyLibraryGamesChanged();
        }

        /// <summary>
        /// Whether a Playnite game update moved any field the overview/start-page projection
        /// reads. An update carrying no before/after pair is treated as affecting it, so an
        /// unknown shape still invalidates rather than going stale.
        /// </summary>
        private static bool UpdateAffectsProjection(ItemUpdatedEventArgs<Game> e)
        {
            var updates = e?.UpdatedItems;
            if (updates == null || updates.Count == 0)
            {
                return true;
            }

            foreach (var update in updates)
            {
                var before = update?.OldData;
                var after = update?.NewData;
                if (before == null || after == null)
                {
                    return true;
                }

                // The fields GamePresentation projects, plus the ones the summary rows sort and
                // group by. Tags, categories, descriptions and the rest are deliberately absent.
                if (!string.Equals(before.Name, after.Name, StringComparison.Ordinal) ||
                    !string.Equals(before.SortingName, after.SortingName, StringComparison.Ordinal) ||
                    !string.Equals(before.Icon, after.Icon, StringComparison.Ordinal) ||
                    !string.Equals(before.CoverImage, after.CoverImage, StringComparison.Ordinal) ||
                    before.Favorite != after.Favorite ||
                    before.Hidden != after.Hidden ||
                    before.Playtime != after.Playtime ||
                    before.LastActivity != after.LastActivity ||
                    !NullableGuidListsMatch(before.PlatformIds, after.PlatformIds) ||
                    !NullableGuidListsMatch(before.RegionIds, after.RegionIds))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool NullableGuidListsMatch(List<Guid> left, List<Guid> right)
        {
            if (ReferenceEquals(left, right))
            {
                return true;
            }

            var leftCount = left?.Count ?? 0;
            var rightCount = right?.Count ?? 0;
            if (leftCount != rightCount)
            {
                return false;
            }

            for (var i = 0; i < leftCount; i++)
            {
                if (left[i] != right[i])
                {
                    return false;
                }
            }

            return true;
        }

        private Task TriggerNewGamesRefreshAsync(List<Guid> gameIds)
        {
            return Task.Run(async () =>
            {
                try
                {
                    var validGameIds = gameIds?
                        .Where(id => id != Guid.Empty)
                        .Distinct()
                        .ToList() ?? new List<Guid>();

                    // Settled first, so a new game a saved filter excludes is never fetched.
                    if (_filterExclusionRules?.HasRules == true)
                    {
                        _filterExclusionRules.ReconcileGamesNow(validGameIds);
                    }

                    // The GameIds path bypasses user exclusions so a manual multi-select menu
                    // refresh can force excluded games; this auto-refresh of newly added games is
                    // not user-initiated, so drop excluded games before requesting the refresh.
                    var excludedGameIds = GameCustomDataLookup.GetExcludedRefreshGameIds(
                        _settingsViewModel?.Settings?.Persisted,
                        _gameCustomDataStore);
                    if (excludedGameIds?.Count > 0)
                    {
                        validGameIds = validGameIds
                            .Where(id => !excludedGameIds.Contains(id))
                            .ToList();
                    }

                    if (validGameIds.Count == 0)
                    {
                        return;
                    }

                    _logger.Info($"Detected {validGameIds.Count} new game(s); starting batched refresh.");
                    await _refreshCoordinator.ExecuteAsync(new RefreshRequest { GameIds = validGameIds }).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    _logger.Error(ex, "Failed batched auto-refresh for newly added games.");
                }
            });
        }

        private Task TriggerRemovedGameCleanupAsync(Game game)
        {
            return Task.Run(() =>
            {
                try
                {
                    _logger.Info($"Detected removed game '{game?.Name}' ({game?.GameId}); removing cached achievements, icons and custom data.");
                    _cacheManager.RemoveGameCache(game.Id);

                    // Custom achievements alone keep a synthetic row alive, and nothing can
                    // reattach them: a re-added game gets a new id.
                    _gameCustomDataStore?.Delete(game.Id);

                    // The game's metadata rows went with its cache and custom data; drop the copies in memory.
                    _metadataState?.ForgetGame(game.Id);
                }
                catch (Exception ex)
                {
                    _logger.Error(ex, $"Failed cleanup for removed game '{game?.Name}' ({game?.GameId}).");
                }
            });
        }
    }
}





