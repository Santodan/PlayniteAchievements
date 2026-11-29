using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Playnite.SDK;
using Playnite.SDK.Events;
using PlayniteAchievements.Models;
using PlayniteAchievements.Models.Settings;
using PlayniteAchievements.Services;
using PlayniteAchievements.Services.Achievements;
using PlayniteAchievements.Services.Cache;
using PlayniteAchievements.Services.Friends;
using PlayniteAchievements.Services.GameCustomData;
using PlayniteAchievements.Services.Refresh;
using PlayniteAchievements.Services.Settings;
using PlayniteAchievements.Services.UI;
using PlayniteAchievements.ViewModels;
using PlayniteAchievements.ViewModels.Items;
using PlayniteAchievements.Views.Helpers;
using PlayniteAchievements.Views.Showcase;
using PlayniteAchievements.Services.UI.Controller;

namespace PlayniteAchievements.Views
{
    public partial class OverviewControl : UserControl, IDisposable, IFullscreenControllerNavigable
    {
        public static readonly DependencyProperty ActiveSubViewProperty =
            DependencyProperty.Register(
                nameof(ActiveSubView),
                typeof(OverviewSubView),
                typeof(OverviewControl),
                new PropertyMetadata(OverviewSubView.Overview, OnActiveSubViewChanged));

        public static readonly DependencyProperty ActiveRefreshHeaderProperty =
            DependencyProperty.Register(
                nameof(ActiveRefreshHeader),
                typeof(IOverviewRefreshHeaderViewModel),
                typeof(OverviewControl),
                new PropertyMetadata(null));

        public static readonly DependencyProperty ShowFriendsClearSelectionProperty =
            DependencyProperty.Register(
                nameof(ShowFriendsClearSelection),
                typeof(bool),
                typeof(OverviewControl),
                new PropertyMetadata(false));

        public static readonly DependencyProperty ScoreCardsBadgeOnlyProperty =
            DependencyProperty.Register(
                nameof(ScoreCardsBadgeOnly),
                typeof(bool),
                typeof(OverviewControl),
                new PropertyMetadata(false));

        private static OverviewSubView _lastSelectedSubView = OverviewSubView.Overview;

        private readonly OverviewViewModel _viewModel;
        private readonly ILogger _logger;
        private readonly PlayniteAchievementsSettings _settings;
        private PersistedSettingsSubscription _persistedSubscription;
        private DebouncedSettingsPersist _controlBarPersist;
        private readonly RefreshRuntime _refreshService;
        private readonly ICacheManager _cacheManager;
        private readonly IFriendCacheManager _friendCache;
        private readonly Action _persistSettingsForUi;
        private readonly AchievementOverridesService _achievementOverridesService;
        private readonly AchievementDataService _achievementDataService;
        private readonly IPlayniteAPI _playniteApi;
        private readonly RefreshEntryPoint _refreshEntryPoint;
        private readonly OverviewLaunchContext _launchContext;
        private const double OverviewColumnRatioChangeThreshold = 0.001d;
        private bool _isActive;
        private Guid? _lastSelectedOverviewGameId;
        private DataGridRow _pendingRightClickRow;
        private bool _committingOverviewSelection;
        private FriendsOverviewControl _friendsOverview;
        private ShowcaseControl _showcase;
        private ShowcaseControl _miniShowcase;
        private readonly DispatcherTimer _showcaseDatabaseRefreshTimer;
        private bool _showcaseDatabaseRefreshPending;
        private volatile bool _isDisposed;
        private DataGrid GameSummariesGrid => GameSummariesGridControl?.InternalDataGrid;

        public OverviewControl()
        {
            InitializeComponent();
        }

        private readonly Common.KeySequenceMatcher _keySequence = new Common.KeySequenceMatcher("jeshibu");
        private Window _keySequenceWindow;

        /// <summary>
        /// Listens on the hosting window rather than the control, so keys count while the overview
        /// is shown even when nothing inside it has focus.
        /// </summary>
        private void AttachKeySequenceWindow(object sender, RoutedEventArgs e)
        {
            DetachKeySequenceWindow(sender, e);
            _keySequenceWindow = Window.GetWindow(this);
            if (_keySequenceWindow != null)
            {
                _keySequenceWindow.PreviewKeyDown += OverviewControl_PreviewKeySequence;
            }
        }

        private void DetachKeySequenceWindow(object sender, RoutedEventArgs e)
        {
            if (_keySequenceWindow != null)
            {
                _keySequenceWindow.PreviewKeyDown -= OverviewControl_PreviewKeySequence;
                _keySequenceWindow = null;
            }
        }

        private void OverviewControl_PreviewKeySequence(object sender, KeyEventArgs e)
        {
            if (!_keySequence.Push(e.Key))
            {
                return;
            }

            var plugin = PlayniteAchievementsPlugin.Instance;
            var directory = UnlockSoundResolver.GetBundledSoundsDirectory(plugin?.GetPluginInstallDirectory());
            if (directory != null)
            {
                plugin.UnlockSounds?.PlayFile(System.IO.Path.Combine(directory, "jb.mp3"), 5.0);
            }
        }

        /// <summary>True when the header is too narrow for full score cards.</summary>
        public bool ScoreCardsBadgeOnly
        {
            get => (bool)GetValue(ScoreCardsBadgeOnlyProperty);
            set => SetValue(ScoreCardsBadgeOnlyProperty, value);
        }

        internal OverviewControl(
            IPlayniteAPI api,
            ILogger logger,
            RefreshRuntime refreshRuntime,
            ICacheManager cacheManager,
            Action persistSettingsForUi,
            AchievementOverridesService achievementOverridesService,
            AchievementDataService achievementDataService,
            GameCustomDataStore gameCustomDataStore,
            RefreshEntryPoint refreshEntryPoint,
            PlayniteAchievementsSettings settings,
            OverviewLaunchContext launchContext = OverviewLaunchContext.Sidebar,
            Func<Services.Widgets.WidgetDataCoordinator> widgetCoordinatorAccessor = null)
        {
            using (Common.PerfScope.Start(logger, "OverviewControl.InitializeComponent", thresholdMs: 30))
            {
                InitializeComponent();
            }

            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
            _settings = settings;
            _controlBarPersist = new DebouncedSettingsPersist(
                this,
                SaveSettings,
                () => PlayniteAchievementsPlugin.Instance?.IsSettingsEditSessionActive == true);
            _refreshService = refreshRuntime ?? throw new ArgumentNullException(nameof(refreshRuntime));
            _cacheManager = cacheManager ?? throw new ArgumentNullException(nameof(cacheManager));
            _friendCache = cacheManager as IFriendCacheManager;
            _persistSettingsForUi = persistSettingsForUi ?? throw new ArgumentNullException(nameof(persistSettingsForUi));
            _achievementOverridesService = achievementOverridesService ?? throw new ArgumentNullException(nameof(achievementOverridesService));
            _achievementDataService = achievementDataService ?? throw new ArgumentNullException(nameof(achievementDataService));
            _playniteApi = api ?? throw new ArgumentNullException(nameof(api));
            _refreshEntryPoint = refreshEntryPoint ?? throw new ArgumentNullException(nameof(refreshEntryPoint));
            _launchContext = launchContext;
            Loaded += AttachKeySequenceWindow;
            Unloaded += DetachKeySequenceWindow;
            if (launchContext == OverviewLaunchContext.Popout)
            {
                HeaderCaptionSpacerRow.Height = new GridLength(0);
            }
            // Playnite raises ItemUpdated for every game property change - playtime ticks while a
            // game runs, install state, metadata edits - and a library sync fires them in bursts.
            // Each refresh rebuilds the whole projection, so the window is long enough that a
            // burst collapses into one rebuild rather than one every few hundred milliseconds.
            _showcaseDatabaseRefreshTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(2000)
            };
            _showcaseDatabaseRefreshTimer.Tick += ShowcaseDatabaseRefreshTimer_Tick;

            using (Common.PerfScope.Start(logger, "OverviewViewModel.Ctor", thresholdMs: 30))
            {
                _viewModel = new OverviewViewModel(
                    refreshRuntime,
                    _persistSettingsForUi,
                    _achievementDataService,
                    gameCustomDataStore,
                    _refreshEntryPoint,
                    api,
                    logger,
                    settings,
                    launchContext,
                    _friendCache,
                    widgetCoordinatorAccessor);
            }

            DataContext = _viewModel;
            // The sidebar overview outlives Unloaded (Playnite unloads it whenever another view
            // is shown) and Dispose releases every grid in it.
            if (launchContext == OverviewLaunchContext.Sidebar)
            {
                GridLifetime.SetOwnerDisposes(this, true);
            }

            // The overview content leaves the tree while another subview is shown, and keeps its
            // bindings meanwhile rather than inheriting nothing.
            OverviewContent.DataContext = _viewModel;
            _viewModel.PropertyChanged += ViewModel_PropertyChanged;
            // Active from construction, so the summary read starts before the sub-view and the
            // mini-showcase are built and runs alongside them; the host's Activate is then a no-op.
            Activate();
            ActiveRefreshHeader = _viewModel;
            // Never restore the Friends subview when the feature is disabled; the subview
            // switch is hidden in that state, which would trap the user in the friends view.
            ActiveSubView =
                _settings?.Persisted?.EnableFriendsFeatures == false &&
                _lastSelectedSubView == OverviewSubView.Friends
                    ? OverviewSubView.Overview
                    : _lastSelectedSubView;
            // Brackets the ShowcaseControl (or friends overview) construction when that sub-view
            // is the one being restored.
            using (Common.PerfScope.Start(logger, "OverviewControl.ApplyActiveSubView", thresholdMs: 30, context: ActiveSubView.ToString()))
            {
                ApplyActiveSubView();
                DetachHiddenSubViews();
            }

            using (Common.PerfScope.Start(logger, "OverviewControl.CreateMiniShowcase", thresholdMs: 30))
            {
                CreateMiniShowcase();
            }
            // Open/close is its own memory question, separate from refresh churn: if either of
            // these stays live after Dispose, the window's whole visual tree, view model, and
            // row set are still rooted and closing the overview cannot return memory.
            Common.LeakWatch.Track("OverviewControl", this);
            Common.LeakWatch.Track("OverviewViewModel", _viewModel);
            Common.MemoryDiagnostics.Log(_logger, "overview.opened", $"context={launchContext}");
            PlayniteAchievementsPlugin.SettingsSaved += Plugin_SettingsSaved;
            if (_settings != null)
            {
                // Tracks the current Persisted instance: CancelEdit replaces it, and a
                // direct subscription would be left on the orphan.
                _persistedSubscription = new PersistedSettingsSubscription(
                    _settings,
                    Persisted_PropertyChanged,
                    () =>
                    {
                        LeaveFriendsSubViewIfDisabled();
                        ApplyMiniShowcaseLayoutState();
                    });
            }

            if (_playniteApi?.Database?.Games != null)
            {
                _playniteApi.Database.Games.ItemUpdated += ShowcaseGames_ItemUpdated;
                _playniteApi.Database.Games.ItemCollectionChanged += ShowcaseGames_ItemCollectionChanged;
                IsVisibleChanged += Showcase_IsVisibleChanged;
            }
        }

        public OverviewSubView ActiveSubView
        {
            get => (OverviewSubView)GetValue(ActiveSubViewProperty);
            set => SetValue(ActiveSubViewProperty, value);
        }

        public IOverviewRefreshHeaderViewModel ActiveRefreshHeader
        {
            get => (IOverviewRefreshHeaderViewModel)GetValue(ActiveRefreshHeaderProperty);
            set => SetValue(ActiveRefreshHeaderProperty, value);
        }

        public bool ShowFriendsClearSelection
        {
            get => (bool)GetValue(ShowFriendsClearSelectionProperty);
            set => SetValue(ShowFriendsClearSelectionProperty, value);
        }

        private static void OnActiveSubViewChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
        {
            if (sender is OverviewControl control)
            {
                control.ApplyActiveSubView();
            }
        }

        private void ApplyActiveSubView()
        {
            _lastSelectedSubView = ActiveSubView;

            if (ActiveSubView == OverviewSubView.Friends)
            {
                EnsureFriendsOverviewCreated();
                ActiveRefreshHeader = _friendsOverview?.RefreshHeader ?? _viewModel;
            }
            else if (ActiveSubView == OverviewSubView.Showcase)
            {
                EnsureShowcaseCreated();
                ActiveRefreshHeader = _viewModel;
                if (_showcaseDatabaseRefreshPending)
                {
                    QueueShowcaseDatabaseRefresh();
                }
            }
            else
            {
                ActiveRefreshHeader = _viewModel;
            }

            // A subview shown during a visit stays in the tree, collapsed while another one shows,
            // so switching back to it only changes visibility. DetachHiddenSubViews takes the
            // hidden ones out once the sidebar view is hidden.
            if (ActiveSubView == OverviewSubView.Overview)
            {
                OverviewContentHost.Child = OverviewContent;
            }
            else if (ActiveSubView == OverviewSubView.Friends)
            {
                FriendsOverviewContentHost.Content = _friendsOverview;
            }
            else
            {
                ShowcaseContentHost.Content = _showcase;
            }

            OverviewContentHost.Visibility = VisibleWhenActive(OverviewSubView.Overview);
            FriendsOverviewContentHost.Visibility = VisibleWhenActive(OverviewSubView.Friends);
            ShowcaseContentHost.Visibility = VisibleWhenActive(OverviewSubView.Showcase);

            UpdateFriendsClearSelectionState();
            UpdateFriendsActive();
        }

        // The friends reads follow data changes only while it is the shown subview of an active overview.
        private void UpdateFriendsActive() =>
            _friendsOverview?.ViewModel?.SetActive(_isActive && ActiveSubView == OverviewSubView.Friends);

        /// <summary>
        /// Switches to the Showcase on the given page. Before the Showcase exists the page is
        /// chosen up front, so it is built once, on that page.
        /// </summary>
        internal void ShowShowcasePage(string pageId)
        {
            var showcase = _settings?.Persisted?.Showcase;
            if (_showcase == null
                && showcase?.Pages?.Any(page => string.Equals(page?.PageId, pageId, StringComparison.OrdinalIgnoreCase)) == true)
            {
                showcase.LastSelectedPageId = pageId;
            }

            ActiveSubView = OverviewSubView.Showcase;
            _showcase?.SelectPageById(pageId);
        }

        private void EnsureShowcaseCreated()
        {
            if (_showcase != null)
            {
                return;
            }

            _showcase = new ShowcaseControl(
                _viewModel,
                _settings,
                _persistSettingsForUi,
                _playniteApi);
            ShowcaseHeaderHost.Content = _showcase.DetachHeaderBar();
        }

        private void EnsureFriendsOverviewCreated()
        {
            if (_friendsOverview != null)
            {
                return;
            }

            _friendsOverview = new FriendsOverviewControl(
                _logger,
                _friendCache,
                _refreshEntryPoint,
                _refreshService,
                _settings,
                _persistSettingsForUi,
                _launchContext,
                _playniteApi,
                _cacheManager,
                _achievementOverridesService)
            {
                IsEmbedded = true
            };

            if (_friendsOverview.ViewModel != null)
            {
                _friendsOverview.ViewModel.PropertyChanged += FriendsViewModel_PropertyChanged;
            }

            // What opening the friends view costs, once its first reads have landed.
            PlayniteAchievementsPlugin.Instance?.ScheduleRetentionDiagnostics("friends.opened", delaySeconds: 8);
        }

        private void FriendsViewModel_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e == null ||
                string.IsNullOrEmpty(e.PropertyName) ||
                e.PropertyName == nameof(FriendsOverviewViewModel.HasAnySelection))
            {
                UpdateFriendsClearSelectionState();
            }
        }

        private void UpdateFriendsClearSelectionState()
        {
            ShowFriendsClearSelection =
                ActiveSubView == OverviewSubView.Friends &&
                _friendsOverview?.HasAnySelection == true;
        }

        private void Persisted_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e?.PropertyName == nameof(PersistedSettings.EnableFriendsFeatures))
            {
                LeaveFriendsSubViewIfDisabled();
            }
            else if (e?.PropertyName == nameof(PersistedSettings.ShowOverviewMiniShowcase) ||
                     e?.PropertyName == nameof(PersistedSettings.OverviewMiniShowcaseHeight))
            {
                ApplyMiniShowcaseLayoutState();
            }
        }

        // The subview switch is hidden when friends features are off, so staying on the
        // friends subview would trap the user there.
        private void LeaveFriendsSubViewIfDisabled()
        {
            if (_settings?.Persisted?.EnableFriendsFeatures == false &&
                ActiveSubView == OverviewSubView.Friends)
            {
                ActiveSubView = OverviewSubView.Overview;
            }
        }

        // Invoked by AchievementHotkeyService when F5 is pressed while focus is within this view.
        // Runs the main refresh, honoring the refresh-mode selector.
        public void TriggerHotkeyRefresh()
        {
            var command = ActiveRefreshHeader?.RefreshCommand;
            if (command != null && command.CanExecute(null))
            {
                command.Execute(null);
            }
        }

        public void Activate()
        {
            if (_isActive) return;
            _isActive = true;
            _viewModel?.SetActive(true);
            UpdateFriendsActive();
            FocusInitialFullscreenControllerTarget();
        }

        private void FocusInitialFullscreenControllerTarget()
        {
            try
            {
                if (_playniteApi?.ApplicationInfo?.Mode != ApplicationMode.Fullscreen)
                {
                    return;
                }

                FocusActiveSubViewControllerTarget();
            }
            catch
            {
                // Focus seeding is best-effort; activation should not fail if Playnite state is unavailable.
            }
        }

        private void FocusActiveSubViewControllerTarget()
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!_isActive || !IsVisible)
                {
                    return;
                }

                if (ActiveSubView == OverviewSubView.Friends)
                {
                    FriendsSubViewButton?.Focus();
                    return;
                }

                if (ActiveSubView == OverviewSubView.Showcase)
                {
                    _showcase?.FocusInitialTarget();
                    return;
                }

                if (!FocusLeftFilterArea())
                {
                    FocusOverviewGrid();
                }
            }), DispatcherPriority.Input);
        }

        // Steps through the sub-views in switch-button order, skipping Friends when its button is hidden.
        // Stops at either end rather than wrapping.
        private void MoveSubView(int direction)
        {
            var order = _settings?.Persisted?.EnableFriendsFeatures == false
                ? new[] { OverviewSubView.Overview, OverviewSubView.Showcase }
                : new[] { OverviewSubView.Overview, OverviewSubView.Friends, OverviewSubView.Showcase };

            var index = Array.IndexOf(order, ActiveSubView);
            var target = index < 0 ? 0 : index + direction;
            if (target < 0 || target >= order.Length || order[target] == ActiveSubView)
            {
                return;
            }

            ActiveSubView = order[target];
            FocusActiveSubViewControllerTarget();
        }

        private Visibility VisibleWhenActive(OverviewSubView subView) =>
            ActiveSubView == subView ? Visibility.Visible : Visibility.Collapsed;

        // Every subview in the tree is walked, restyled and re-read on each tree change, and
        // Playnite makes one each time the sidebar view is left or shown. Out of the window, the
        // hidden ones leave the tree until they are shown again, so the next visit carries only
        // the shown one.
        private void DetachHiddenSubViews()
        {
            if (ActiveSubView != OverviewSubView.Overview)
            {
                OverviewContentHost.Child = null;
            }

            if (ActiveSubView != OverviewSubView.Friends)
            {
                FriendsOverviewContentHost.Content = null;
            }

            if (ActiveSubView != OverviewSubView.Showcase)
            {
                ShowcaseContentHost.Content = null;
            }
        }

        public void Deactivate()
        {
            if (!_isActive) return;
            _isActive = false;
            _viewModel?.SetActive(false);
            UpdateFriendsActive();
            // Once the frame showing the other view is drawn, so it does not wait for this; a
            // return before then keeps them for that visit.
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!_isActive && !_isDisposed)
                {
                    DetachHiddenSubViews();
                }
            }), DispatcherPriority.ContextIdle);
        }

        public void RefreshView()
        {
            _ = _viewModel?.RefreshAfterSettingsSavedAsync();
        }

        public void Dispose()
        {
            _isDisposed = true;
            using var perf = Common.PerfScope.Start(_logger, "OverviewControl.Dispose", thresholdMs: 30);
            try
            {
                Deactivate();
                if (_viewModel != null)
                {
                    _viewModel.PropertyChanged -= ViewModel_PropertyChanged;
                }
                PlayniteAchievementsPlugin.SettingsSaved -= Plugin_SettingsSaved;
                // Dispose alone drops a pending save, and a host may dispose this control before
                // its Unloaded fires, so flush the last control bar toggle here.
                _controlBarPersist?.Flush();
                _controlBarPersist?.Dispose();
                _controlBarPersist = null;
                _persistedSubscription?.Dispose();
                _persistedSubscription = null;
                if (_friendsOverview?.ViewModel != null)
                {
                    _friendsOverview.ViewModel.PropertyChanged -= FriendsViewModel_PropertyChanged;
                }
                GameSummariesGridControl?.Dispose();
                RecentAchievementsDataGrid?.Dispose();
                SidebarAllAchievementsDataGrid?.Dispose();
                GameAchievementsGrid?.Dispose();
                _friendsOverview?.Dispose();
                _showcase?.Dispose();
                _miniShowcase?.Dispose();
                _showcaseDatabaseRefreshTimer?.Stop();
                if (_playniteApi?.Database?.Games != null)
                {
                    _playniteApi.Database.Games.ItemUpdated -= ShowcaseGames_ItemUpdated;
                    _playniteApi.Database.Games.ItemCollectionChanged -= ShowcaseGames_ItemCollectionChanged;
                }

                IsVisibleChanged -= Showcase_IsVisibleChanged;
                _viewModel?.Dispose();

                // Reported after a delay and a forced collection: the OverviewControl /
                // OverviewViewModel live counts in this line are the direct answer to whether
                // closing the overview actually releases it.
                PlayniteAchievementsPlugin.Instance?.ScheduleRetentionDiagnostics(
                    "overview.closed",
                    delaySeconds: 8);
            }
            catch (Exception ex)
            {
                _logger?.Error(ex, "OverviewControl dispose failed.");
            }
        }

        #region Event Handlers

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            ApplyOverviewColumnRatio();
            ResetOverviewSortDirection();
            ResetAchievementsSortDirection();
            // What opening the overview costs, once its first reads have landed.
            PlayniteAchievementsPlugin.Instance?.ScheduleRetentionDiagnostics("overview.opened", delaySeconds: 8);
            ResetRecentAchievementsSortDirection();
            ResetSidebarAllAchievementsSortDirection();
        }

        private void Plugin_SettingsSaved(object sender, EventArgs e)
        {
            ResetOverviewSortDirection();
            ResetAchievementsSortDirection();
            ResetRecentAchievementsSortDirection();
            ResetSidebarAllAchievementsSortDirection();

            // Belt and braces alongside the persisted-settings subscription, which already
            // covers both a property change and the instance being replaced.
            LeaveFriendsSubViewIfDisabled();
        }

        private void ScoreCardsSlot_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (e.WidthChanged)
            {
                UpdateScoreCardsBadgeOnly();
            }
        }

        /// <summary>
        /// Collapses the header score cards to their badges when the space the header leaves them
        /// is narrower than the full cards need.
        /// </summary>
        private void UpdateScoreCardsBadgeOnly()
        {
            if (_viewModel == null || ScoreCardsSlot == null || ScoreCardsSlot.ActualWidth <= 0)
            {
                return;
            }

            var count = (_viewModel.ShowOverviewScoreCard1 ? 1 : 0) +
                        (_viewModel.ShowOverviewScoreCard2 ? 1 : 0);
            if (count == 0)
            {
                return;
            }

            var cardWidth = TryFindResource("OverviewScoreCardWidth") is double width ? width : 360d;
            var needed = ScoreCardsPanel.Margin.Left + (count * cardWidth);
            if (count > 1)
            {
                needed += ScoreCardsDivider.Width + ScoreCardsDivider.Margin.Left + ScoreCardsDivider.Margin.Right;
            }

            ScoreCardsBadgeOnly = ScoreCardsSlot.ActualWidth < needed;
        }

        private void ViewModel_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (_viewModel == null || e == null) return;

            if (e.PropertyName == nameof(OverviewViewModel.SelectedGameHasCustomAchievementOrder))
            {
                ResetAchievementsSortDirection();
                return;
            }

            if (e.PropertyName == nameof(OverviewViewModel.OverviewSortPath) ||
                e.PropertyName == nameof(OverviewViewModel.OverviewSortDirection))
            {
                ResetOverviewSortDirection();
                return;
            }

            if (e.PropertyName == nameof(OverviewViewModel.SidebarAllSortPath) ||
                e.PropertyName == nameof(OverviewViewModel.SidebarAllSortDirection))
            {
                ResetSidebarAllAchievementsSortDirection();
                return;
            }

            if (string.IsNullOrEmpty(e.PropertyName)
                || e.PropertyName == nameof(OverviewViewModel.ShowOverviewScoreCard1)
                || e.PropertyName == nameof(OverviewViewModel.ShowOverviewScoreCard2))
            {
                UpdateScoreCardsBadgeOnly();
            }

            if (e.PropertyName != nameof(OverviewViewModel.IsGameSelected) &&
                e.PropertyName != nameof(OverviewViewModel.IsSelectedGameContentReady)) return;

            // Defer sort updates to Render priority so they batch with the panel visibility change.
            // The selected-game grid normalizes from its visibility/size events; refreshing here
            // reapplies persisted widths and produces a second visible layout pass.
            Dispatcher.BeginInvoke(new Action(() =>
            {
                ResetAchievementsSortDirection();

                if (_viewModel.IsGameSelected)
                {
                    return;
                }

                ResetRecentAchievementsToDefaultSort();
                RecentAchievementsDataGrid?.Refresh();
                SidebarAllAchievementsDataGrid?.Refresh();
            }), DispatcherPriority.Render);
        }

        private void OverviewSubViewButton_Click(object sender, RoutedEventArgs e)
        {
            ActiveSubView = OverviewSubView.Overview;
        }

        private void FriendsSubViewButton_Click(object sender, RoutedEventArgs e)
        {
            ActiveSubView = OverviewSubView.Friends;
        }

        private void ShowcaseSubViewButton_Click(object sender, RoutedEventArgs e)
        {
            ActiveSubView = OverviewSubView.Showcase;
        }

        private void YearReviewButton_Click(object sender, RoutedEventArgs e)
        {
            PlayniteAchievementsPlugin.Instance?.OpenYearReviewWindow();
        }

        private void ShowcaseGames_ItemUpdated(
            object sender,
            ItemUpdatedEventArgs<Playnite.SDK.Models.Game> e) =>
            QueueShowcaseDatabaseRefresh();

        private void ShowcaseGames_ItemCollectionChanged(
            object sender,
            ItemCollectionChangedEventArgs<Playnite.SDK.Models.Game> e) =>
            QueueShowcaseDatabaseRefresh();

        // Picks up work deferred while the dashboard was hidden.
        private void Showcase_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (IsVisible && _showcaseDatabaseRefreshPending)
            {
                QueueShowcaseDatabaseRefresh();
            }
        }

        private void QueueShowcaseDatabaseRefresh()
        {
            if (_isDisposed)
            {
                return;
            }

            // Playnite may raise database collection events from a library-update worker.
            // Marshal before touching dependency properties or the DispatcherTimer, both of
            // which belong to this control's UI dispatcher.
            if (!Dispatcher.CheckAccess())
            {
                _ = Dispatcher.BeginInvoke(
                    new Action(QueueShowcaseDatabaseRefresh),
                    DispatcherPriority.Background);
                return;
            }

            if (_isDisposed)
            {
                return;
            }

            _showcaseDatabaseRefreshPending = true;

            // Only rebuild for a dashboard the user is actually looking at. A hidden control
            // (another Playnite view, a minimized window) keeps the pending flag and refreshes
            // when it comes back, so background library activity costs nothing until then.
            if (ActiveSubView != OverviewSubView.Showcase || !IsVisible)
            {
                return;
            }

            _showcaseDatabaseRefreshTimer.Stop();
            _showcaseDatabaseRefreshTimer.Start();
        }

        private void ShowcaseDatabaseRefreshTimer_Tick(object sender, EventArgs e)
        {
            _showcaseDatabaseRefreshTimer.Stop();
            if (!_showcaseDatabaseRefreshPending || ActiveSubView != OverviewSubView.Showcase || !IsVisible)
            {
                return;
            }

            // A running refresh already reconciles the view model through its own delta
            // path, and its tag-sync writes raise ItemUpdated per game - a full rebuild per
            // burst would stack whole-library projection builds on top of the run. Keep the
            // pending flag and re-arm so one rebuild lands after the run ends.
            if (_refreshService?.IsRebuilding == true)
            {
                _showcaseDatabaseRefreshTimer.Start();
                return;
            }

            _showcaseDatabaseRefreshPending = false;
            _ = _viewModel?.RefreshViewAsync();
        }

        private void FriendsClearSelectionButton_Click(object sender, RoutedEventArgs e)
        {
            _friendsOverview?.ClearSelectionFromHost();
            UpdateFriendsClearSelectionState();
        }

        private void RefreshModeSelectionButton_Click(object sender, RoutedEventArgs e)
        {
            var header = ActiveRefreshHeader;
            if (header == null)
            {
                return;
            }

            OpenSingleSelectRefreshModeContextMenu(
                RefreshModeSelectionButton,
                header.RefreshModes,
                header.SelectedRefreshMode,
                selectedKey => header.SelectedRefreshMode = selectedKey);
        }

        private void DefaultSortModeButton_Click(object sender, RoutedEventArgs e)
        {
            if (_viewModel == null || !(sender is Button button))
            {
                return;
            }

            var menu = button.ContextMenu;
            if (menu == null)
            {
                return;
            }

            var itemStyle = button.TryFindResource("AchievementMultiSelectMenuItemStyle") as Style;
            var modes = new[]
            {
                (Mode: CompactListSortMode.None, Key: "LOCPlayAch_Common_Default", Fallback: "Default"),
                (Mode: CompactListSortMode.DisplayOrder, Key: "LOCPlayAch_SortMode_RetroAchievements", Fallback: "RetroAchievements"),
                (Mode: CompactListSortMode.Custom, Key: "LOCPlayAch_SortMode_CustomManual", Fallback: "Custom (Manual)")
            };

            menu.Items.Clear();
            foreach (var option in modes)
            {
                var label = ResourceProvider.GetString(option.Key);
                var item = new MenuItem
                {
                    Header = string.IsNullOrWhiteSpace(label) ? option.Fallback : label,
                    IsCheckable = true,
                    IsChecked = _viewModel.DefaultAchievementSortMode == option.Mode
                };
                if (itemStyle != null)
                {
                    item.Style = itemStyle;
                }

                var selectedMode = option.Mode;
                item.Click += (_, __) => _viewModel.DefaultAchievementSortMode = selectedMode;
                menu.Items.Add(item);
            }

            OpenSelectorContextMenu(button, menu);
        }

        private void ToggleDefaultAchievementSortDescending_Click(object sender, RoutedEventArgs e)
        {
            if (_viewModel != null)
            {
                _viewModel.DefaultAchievementSortDescending = !_viewModel.DefaultAchievementSortDescending;
            }
        }

        private void ConfigureDefaultAchievementSort_Click(object sender, RoutedEventArgs e)
        {
            if (ManualAchievementSortDialog.TryShowDialog(_settings, _persistSettingsForUi))
            {
                _viewModel?.RefreshManualSortSettings();
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    ResetOverviewSortDirection();
                    ResetAchievementsSortDirection();
                    ResetRecentAchievementsSortDirection();
                    ResetSidebarAllAchievementsSortDirection();
                    RecentAchievementsDataGrid?.Refresh();
                    SidebarAllAchievementsDataGrid?.Refresh();
                    GameAchievementsGrid?.Refresh();
                }), DispatcherPriority.Render);
            }
        }

        private static void OpenSingleSelectRefreshModeContextMenu(
            Button button,
            IEnumerable<RefreshMode> modes,
            string selectedModeKey,
            Action<string> setSelection)
        {
            if (button == null || setSelection == null)
            {
                return;
            }

            var menu = button.ContextMenu;
            if (menu == null)
            {
                return;
            }

            menu.Items.Clear();
            if (modes == null)
            {
                return;
            }

            var itemStyle = button.TryFindResource("AchievementMultiSelectMenuItemStyle") as Style;
            foreach (var mode in modes.Where(mode => mode != null && !string.IsNullOrWhiteSpace(mode.Key)))
            {
                var modeKey = mode.Key;
                var item = new MenuItem
                {
                    Header = !string.IsNullOrWhiteSpace(mode.ShortDisplayName)
                        ? mode.ShortDisplayName
                        : (!string.IsNullOrWhiteSpace(mode.DisplayName) ? mode.DisplayName : modeKey),
                    IsCheckable = true,
                    IsChecked = string.Equals(modeKey, selectedModeKey, StringComparison.Ordinal)
                };
                if (itemStyle != null)
                {
                    item.Style = itemStyle;
                }
                item.Click += (_, __) => setSelection(modeKey);
                menu.Items.Add(item);
            }

            if (menu.Items.Count == 0)
            {
                return;
            }

            OpenSelectorContextMenu(button, menu);
        }

        private static void OpenSelectorContextMenu(Button button, ContextMenu menu)
        {
            if (button == null || menu == null)
            {
                return;
            }

            RoutedEventHandler onClosed = null;
            onClosed = (_, __) =>
            {
                menu.Closed -= onClosed;
                button.ReleaseMouseCapture();
            };

            menu.Closed += onClosed;
            menu.PlacementTarget = button;
            menu.Placement = PlacementMode.Bottom;
            menu.HorizontalOffset = 0;
            menu.VerticalOffset = 0;
            if (button.IsKeyboardFocusWithin)
            {
                FullscreenControllerNavigationService.OpenContextMenu(button, menu);
            }
            else
            {
                menu.IsOpen = true;
            }
        }

        private void ClearGameSelection_Click(object sender, RoutedEventArgs e)
        {
            _viewModel?.ClearGameSelection();
            _lastSelectedOverviewGameId = null;
        }

        private void ToggleGameSummariesControlBar_Click(object sender, RoutedEventArgs e)
        {
            // Read Persisted at click time: a settings window Cancel replaces the instance.
            var persisted = _settings?.Persisted;
            if (persisted == null)
            {
                return;
            }

            persisted.ShowOverviewGameSummariesGridControlBar = !persisted.ShowOverviewGameSummariesGridControlBar;
            _controlBarPersist?.Schedule();
        }

        private void ToggleRecentAchievementsControlBar_Click(object sender, RoutedEventArgs e)
        {
            var persisted = _settings?.Persisted;
            if (persisted == null)
            {
                return;
            }

            persisted.ShowOverviewRecentAchievementsGridControlBar = !persisted.ShowOverviewRecentAchievementsGridControlBar;
            _controlBarPersist?.Schedule();
        }

        private void ToggleSelectedGameControlBar_Click(object sender, RoutedEventArgs e)
        {
            var persisted = _settings?.Persisted;
            if (persisted == null)
            {
                return;
            }

            persisted.ShowOverviewSelectedGameGridControlBar = !persisted.ShowOverviewSelectedGameGridControlBar;
            _controlBarPersist?.Schedule();
        }

        private void GameNameBreadcrumb_Click(object sender, MouseButtonEventArgs e)
        {
            if (_viewModel?.IsSelectedGameDrilledIntoCategory == true)
            {
                GameAchievementsGrid.ExitDrilledCategory();
            }
        }

        public bool HandleFullscreenControllerInput(ControllerInput input)
        {
            if (_viewModel == null)
            {
                return false;
            }

            if (FullscreenControllerNavigationService.IsLeftTriggerInput(input))
            {
                MoveSubView(-1);
                return true;
            }

            if (FullscreenControllerNavigationService.IsRightTriggerInput(input))
            {
                MoveSubView(1);
                return true;
            }

            if (ActiveSubView == OverviewSubView.Friends)
            {
                return HandleFriendsControllerInput(input);
            }

            if (ActiveSubView == OverviewSubView.Showcase)
            {
                if (FullscreenControllerNavigationService.IsLeftShoulderInput(input))
                {
                    return _showcase?.MovePage(-1) == true;
                }

                if (FullscreenControllerNavigationService.IsRightShoulderInput(input))
                {
                    return _showcase?.MovePage(1) == true;
                }

                if (FullscreenControllerNavigationService.IsBackInput(input))
                {
                    return TryHandleControllerBack();
                }

                if (FullscreenControllerNavigationService.IsAcceptInput(input))
                {
                    return FullscreenControllerNavigationService.ActivateFocusedElement();
                }

                return false;
            }

            if (FullscreenControllerNavigationService.IsBackInput(input))
            {
                return TryHandleControllerBack();
            }

            if (FullscreenControllerNavigationService.IsSecondaryClickInput(input))
            {
                return TryHandleControllerSecondaryClick();
            }

            if (FullscreenControllerNavigationService.IsAcceptInput(input))
            {
                return TryHandleControllerActivation();
            }

            if (input == ControllerInput.DPadUp || input == ControllerInput.LeftStickUp)
            {
                return TryHandleControllerUp();
            }

            if (input == ControllerInput.DPadDown || input == ControllerInput.LeftStickDown)
            {
                return TryHandleControllerDown();
            }

            if (input == ControllerInput.DPadLeft || input == ControllerInput.LeftStickLeft)
            {
                return TryHandleControllerLeft();
            }

            if (input == ControllerInput.DPadRight || input == ControllerInput.LeftStickRight)
            {
                return TryHandleControllerRight();
            }

            return false;
        }

        private bool HandleFriendsControllerInput(ControllerInput input)
        {
            if (FullscreenControllerNavigationService.IsBackInput(input))
            {
                return TryHandleControllerBack();
            }

            if (FullscreenControllerNavigationService.IsSecondaryClickInput(input))
            {
                return _friendsOverview?.OpenFocusedControlBarMenuForController() == true ||
                       TryOpenFocusedSelectorContextMenu();
            }

            if (FullscreenControllerNavigationService.IsAcceptInput(input))
            {
                return FullscreenControllerNavigationService.ActivateFocusedElement();
            }

            return false;
        }

        private bool TryHandleControllerUp()
        {
            var focusedGrid = GetFocusedOverviewGrid();
            if (focusedGrid != null)
            {
                if (IsGridColumnHeaderFocused(focusedGrid))
                {
                    return FocusFilterAreaForGrid(focusedGrid);
                }

                if (IsGridAtFirstRow(focusedGrid))
                {
                    return FocusColumnHeaderForGrid(focusedGrid) || FocusFilterAreaForGrid(focusedGrid);
                }
            }

            return false;
        }

        private bool TryHandleControllerDown()
        {
            var focusedGrid = GetFocusedOverviewGrid();
            if (focusedGrid != null && IsGridColumnHeaderFocused(focusedGrid))
            {
                return FullscreenControllerNavigationService.FocusDataGrid(focusedGrid);
            }

            if (IsKeyboardFocusWithinLeftFilterArea())
            {
                return FocusColumnHeaderForGrid(GameSummariesGrid) || FocusOverviewGrid();
            }
            if (IsKeyboardFocusWithinRightFilterArea())
            {
                var grid = GetActiveRightGrid();
                return FocusColumnHeaderForGrid(grid) || FocusActiveRightGrid();
            }
            return false;
        }

        private bool TryHandleControllerLeft()
        {
            var focusedGrid = GetFocusedOverviewGrid();
            if (focusedGrid != null)
            {
                if (ReferenceEquals(focusedGrid, RecentAchievementsDataGrid?.InternalDataGrid) ||
                    ReferenceEquals(focusedGrid, SidebarAllAchievementsDataGrid?.InternalDataGrid) ||
                    ReferenceEquals(focusedGrid, GameAchievementsGrid?.InternalDataGrid))
                {
                    return FocusOverviewGrid(focusedGrid.SelectedIndex);
                }
            }

            if (IsKeyboardFocusWithinRightFilterArea())
            {
                if (FocusFilterElementByDelta(GetRightFilterControllerElements(), -1))
                {
                    return true;
                }

                return FocusLeftFilterArea(preferLast: true);
            }

            if (IsKeyboardFocusWithinLeftFilterArea())
            {
                return FocusFilterElementByDelta(GetLeftFilterControllerElements(), -1);
            }

            return false;
        }

        private bool TryHandleControllerRight()
        {
            var focusedGrid = GetFocusedOverviewGrid();
            if (focusedGrid != null)
            {
                if (ReferenceEquals(focusedGrid, GameSummariesGrid))
                {
                    return FocusActiveRightGrid(focusedGrid.SelectedIndex);
                }
            }

            if (IsKeyboardFocusWithinLeftFilterArea())
            {
                if (FocusFilterElementByDelta(GetLeftFilterControllerElements(), 1))
                {
                    return true;
                }

                return FocusRightFilterArea();
            }

            if (IsKeyboardFocusWithinRightFilterArea())
            {
                return FocusFilterElementByDelta(GetRightFilterControllerElements(), 1);
            }

            return false;
        }

        private bool TryHandleControllerBack()
        {
            var command = _viewModel?.CloseViewCommand;
            if (command == null || !command.CanExecute(null))
            {
                return false;
            }

            command.Execute(null);
            return true;
        }

        private bool TryHandleControllerActivation()
        {
            var focusedGrid = GetFocusedOverviewGrid();
            if (IsGridColumnHeaderFocused(focusedGrid))
            {
                return ActivateFocusedGridColumnHeader(focusedGrid);
            }

            if (GameSummariesGrid?.IsKeyboardFocusWithin == true)
            {
                return TrySelectFocusedOverviewGame();
            }

            if (RecentAchievementsDataGrid?.IsKeyboardFocusWithin == true)
            {
                return RecentAchievementsDataGrid.ActivateSelectedItem();
            }

            if (SidebarAllAchievementsDataGrid?.IsKeyboardFocusWithin == true)
            {
                return SidebarAllAchievementsDataGrid.ActivateSelectedItem();
            }

            if (GameAchievementsGrid?.IsKeyboardFocusWithin == true)
            {
                return GameAchievementsGrid.ActivateSelectedItem();
            }

            return FullscreenControllerNavigationService.ActivateFocusedElement();
        }

        private bool TryHandleControllerSecondaryClick()
        {
            if (TryOpenFocusedSelectorContextMenu())
            {
                return true;
            }

            var focusedGrid = GetFocusedOverviewGrid();
            if (focusedGrid == null)
            {
                return false;
            }

            if (IsGridColumnHeaderFocused(focusedGrid))
            {
                return TryOpenColumnVisibilityMenuForController(focusedGrid);
            }

            return TryOpenSelectedGridRowContextMenu(focusedGrid);
        }

        private bool FocusOverviewGrid(int? preferredIndex = null)
        {
            return FullscreenControllerNavigationService.FocusDataGrid(GameSummariesGrid, preferredIndex);
        }

        private bool FocusActiveRightGrid(int? preferredIndex = null)
        {
            var grid = GetActiveRightGrid();
            return grid != null && FullscreenControllerNavigationService.FocusDataGrid(grid, preferredIndex);
        }

        private DataGrid GetActiveRightGrid()
        {
            var control = (GameAchievementsGrid?.IsVisible == true && _viewModel?.IsSelectedGameContentReady == true)
                ? (object)GameAchievementsGrid
                : _viewModel?.IsAllAchievementsTabSelected == true
                    ? (object)SidebarAllAchievementsDataGrid
                    : (object)RecentAchievementsDataGrid;

            return (control as Controls.AchievementDataGridControl)?.InternalDataGrid;
        }

        private bool FocusColumnHeaderForGrid(DataGrid grid)
        {
            return grid != null && FullscreenControllerNavigationService.FocusDataGridColumnHeader(grid);
        }

        private bool FocusFilterAreaForGrid(DataGrid grid)
        {
            if (ReferenceEquals(grid, GameSummariesGrid))
            {
                return FocusLeftFilterArea();
            }
            return FocusRightFilterArea();
        }

        private bool FocusLeftFilterArea(bool preferLast = false)
        {
            return FocusFilterArea(GetLeftFilterControllerElements(), preferLast);
        }

        private bool FocusRightFilterArea(bool preferLast = false)
        {
            return FocusFilterArea(GetRightFilterControllerElements(), preferLast);
        }

        private static bool FocusFilterArea(IList<UIElement> elements, bool preferLast)
        {
            if (elements == null || elements.Count == 0)
            {
                return false;
            }

            return FullscreenControllerNavigationService.FocusFirstElement(
                preferLast ? elements.Reverse().ToArray() : elements);
        }

        private static bool FocusFilterElementByDelta(IList<UIElement> elements, int delta)
        {
            return FullscreenControllerNavigationService.FocusElementByDelta(elements, delta);
        }

        private bool TryOpenSelectedGridRowContextMenu(DataGrid grid)
        {
            if (grid == null)
            {
                return false;
            }

            var row = FullscreenControllerNavigationService.GetTargetDataGridRow(grid);
            if (row == null)
            {
                return false;
            }

            return OpenContextMenuForRow(row, useControllerPlacement: true);
        }

        private bool TryOpenColumnVisibilityMenuForController(DataGrid grid)
        {
            if (grid == null || !IsGridColumnHeaderFocused(grid))
            {
                return false;
            }

            if (ReferenceEquals(grid, GameSummariesGrid))
            {
                return GameSummariesGridControl?.OpenColumnVisibilityMenuForController() == true;
            }

            if (ReferenceEquals(grid, RecentAchievementsDataGrid?.InternalDataGrid))
            {
                return RecentAchievementsDataGrid.OpenColumnVisibilityMenuForController();
            }

            if (ReferenceEquals(grid, SidebarAllAchievementsDataGrid?.InternalDataGrid))
            {
                return SidebarAllAchievementsDataGrid.OpenColumnVisibilityMenuForController();
            }

            if (ReferenceEquals(grid, GameAchievementsGrid?.InternalDataGrid))
            {
                return GameAchievementsGrid.OpenColumnVisibilityMenuForController();
            }

            return false;
        }

        private bool IsGridColumnHeaderFocused(DataGrid grid)
        {
            if (grid == null)
            {
                return false;
            }

            return FullscreenControllerNavigationService.IsFocusWithinDataGridColumnHeader(grid);
        }

        private bool ActivateFocusedGridColumnHeader(DataGrid grid)
        {
            if (ReferenceEquals(grid, GameSummariesGrid))
            {
                return GameSummariesGridControl?.ActivateFocusedColumnHeaderForController() == true;
            }

            if (ReferenceEquals(grid, RecentAchievementsDataGrid?.InternalDataGrid))
            {
                return RecentAchievementsDataGrid.ActivateFocusedColumnHeaderForController();
            }

            if (ReferenceEquals(grid, SidebarAllAchievementsDataGrid?.InternalDataGrid))
            {
                return SidebarAllAchievementsDataGrid.ActivateFocusedColumnHeaderForController();
            }

            if (ReferenceEquals(grid, GameAchievementsGrid?.InternalDataGrid))
            {
                return GameAchievementsGrid.ActivateFocusedColumnHeaderForController();
            }

            return false;
        }

        private bool TryOpenFocusedSelectorContextMenu()
        {
            if (GameSummariesGridControl?.OpenFocusedControlBarMenuForController() == true ||
                RecentAchievementsDataGrid?.OpenFocusedControlBarMenuForController() == true ||
                SidebarAllAchievementsDataGrid?.OpenFocusedControlBarMenuForController() == true ||
                GameAchievementsGrid?.OpenFocusedControlBarMenuForController() == true)
            {
                return true;
            }

            var focusedButton = VisualTreeHelpers.FindVisualParent<Button>(
                                    Keyboard.FocusedElement as DependencyObject)
                                ?? Keyboard.FocusedElement as Button;
            if (focusedButton == null)
            {
                return false;
            }

            if (ReferenceEquals(focusedButton, RefreshModeSelectionButton))
            {
                RefreshModeSelectionButton_Click(focusedButton, new RoutedEventArgs());
                return RefreshModeSelectionButton.ContextMenu?.IsOpen == true;
            }

            if (ReferenceEquals(focusedButton, DefaultSortModeButton))
            {
                DefaultSortModeButton_Click(focusedButton, new RoutedEventArgs());
                return DefaultSortModeButton.ContextMenu?.IsOpen == true;
            }

            return false;
        }

        private DataGrid GetFocusedOverviewGrid()
        {
            var focused = Keyboard.FocusedElement as DependencyObject;
            var focusedGrid = VisualTreeHelpers.FindVisualParent<DataGrid>(focused)
                              ?? focused as DataGrid;

            if (IsOverviewGrid(focusedGrid))
            {
                return focusedGrid;
            }

            if (GameSummariesGrid?.IsKeyboardFocusWithin == true)
            {
                return GameSummariesGrid;
            }

            if (RecentAchievementsDataGrid?.IsKeyboardFocusWithin == true)
            {
                return RecentAchievementsDataGrid.InternalDataGrid;
            }

            if (SidebarAllAchievementsDataGrid?.IsKeyboardFocusWithin == true)
            {
                return SidebarAllAchievementsDataGrid.InternalDataGrid;
            }

            if (GameAchievementsGrid?.IsKeyboardFocusWithin == true)
            {
                return GameAchievementsGrid.InternalDataGrid;
            }

            return null;
        }

        private bool IsOverviewGrid(DataGrid grid)
        {
            return grid != null &&
                   (ReferenceEquals(grid, GameSummariesGrid) ||
                    ReferenceEquals(grid, RecentAchievementsDataGrid?.InternalDataGrid) ||
                    ReferenceEquals(grid, SidebarAllAchievementsDataGrid?.InternalDataGrid) ||
                    ReferenceEquals(grid, GameAchievementsGrid?.InternalDataGrid));
        }

        private static bool IsGridAtFirstRow(DataGrid grid)
        {
            if (grid?.Items == null || grid.Items.Count == 0)
            {
                return false;
            }

            var focusedRow = FullscreenControllerNavigationService.FindAncestor<DataGridRow>(
                Keyboard.FocusedElement as DependencyObject);
            if (focusedRow != null &&
                ReferenceEquals(ItemsControl.ItemsControlFromItemContainer(focusedRow), grid))
            {
                return focusedRow.GetIndex() <= 0;
            }

            return grid.SelectedIndex <= 0;
        }

        private bool IsKeyboardFocusWithinLeftPane()
        {
            return IsKeyboardFocusWithinLeftFilterArea() ||
                   GameSummariesGrid?.IsKeyboardFocusWithin == true;
        }

        private bool IsKeyboardFocusWithinRightPane()
        {
            return IsKeyboardFocusWithinRightFilterArea() ||
                   RecentAchievementsDataGrid?.IsKeyboardFocusWithin == true ||
                   SidebarAllAchievementsDataGrid?.IsKeyboardFocusWithin == true ||
                   GameAchievementsGrid?.IsKeyboardFocusWithin == true;
        }

        private bool IsKeyboardFocusWithinLeftFilterArea()
        {
            return GameSummariesGridControl?.IsControlBarFocusedForController() == true;
        }

        private bool IsKeyboardFocusWithinRightFilterArea()
        {
            return RecentAchievementsDataGrid?.IsControlBarFocusedForController() == true ||
                   SidebarAllAchievementsDataGrid?.IsControlBarFocusedForController() == true ||
                   GameAchievementsGrid?.IsControlBarFocusedForController() == true ||
                   ClearGameSelectionButton?.IsKeyboardFocusWithin == true;
        }

        private bool IsKeyboardFocusWithinHeaderArea()
        {
            return CloseViewButton?.IsKeyboardFocusWithin == true ||
                   OverviewSubViewButton?.IsKeyboardFocusWithin == true ||
                   FriendsSubViewButton?.IsKeyboardFocusWithin == true ||
                   ShowcaseSubViewButton?.IsKeyboardFocusWithin == true ||
                   RefreshModeSelectionButton?.IsKeyboardFocusWithin == true ||
                   RefreshActionButton?.IsKeyboardFocusWithin == true ||
                   DefaultSortModeButton?.IsKeyboardFocusWithin == true ||
                   FriendsClearSelectionButton?.IsKeyboardFocusWithin == true;
        }

        private bool TrySelectFocusedOverviewGame()
        {
            var item = GameSummariesGrid?.SelectedItem as GameSummaryItem
                       ?? GameSummariesGrid?.CurrentItem as GameSummaryItem;
            if (item == null)
            {
                return false;
            }

            if (IsCommittedOverviewGame(item))
            {
                return ClearCommittedOverviewGameSelection();
            }

            return CommitOverviewGameSelection(item);
        }

        private bool IsCommittedOverviewGame(GameSummaryItem item)
        {
            return item?.PlayniteGameId.HasValue == true &&
                   _viewModel?.SelectedGame?.PlayniteGameId.HasValue == true &&
                   item.PlayniteGameId.Value == _viewModel.SelectedGame.PlayniteGameId.Value;
        }

        private bool CommitOverviewGameSelection(GameSummaryItem item)
        {
            if (item == null || _viewModel == null)
            {
                return false;
            }

            var currentGameId = item.PlayniteGameId;
            var gameChanged = !_lastSelectedOverviewGameId.HasValue ||
                              currentGameId != _lastSelectedOverviewGameId.Value;

            _committingOverviewSelection = true;
            try
            {
                _viewModel.SelectedGame = item;
                _lastSelectedOverviewGameId = currentGameId;
            }
            finally
            {
                _committingOverviewSelection = false;
            }

            if (gameChanged)
            {
                ResetAchievementsSortDirection();
                ResetAchievementsScrollPosition();
            }

            return true;
        }

        private bool ClearCommittedOverviewGameSelection()
        {
            if (_viewModel == null)
            {
                return false;
            }

            _committingOverviewSelection = true;
            try
            {
                _viewModel.ClearGameSelection();
                _lastSelectedOverviewGameId = null;
            }
            finally
            {
                _committingOverviewSelection = false;
            }

            return true;
        }

        private IList<UIElement> GetLeftFilterControllerElements()
        {
            var controlBarElements = GameSummariesGridControl?.GetControlBarControllerElements();
            if (controlBarElements != null && controlBarElements.Count > 0)
            {
                return controlBarElements;
            }

            return new List<UIElement>();
        }

        private IList<UIElement> GetRightFilterControllerElements()
        {
            var elements = new List<UIElement>();
            var recentElements = RecentAchievementsDataGrid?.GetControlBarControllerElements();
            if (recentElements != null)
            {
                elements.AddRange(recentElements);
            }

            var allElements = SidebarAllAchievementsDataGrid?.GetControlBarControllerElements();
            if (allElements != null)
            {
                elements.AddRange(allElements);
            }

            var selectedGameElements = GameAchievementsGrid?.GetControlBarControllerElements();
            if (selectedGameElements != null)
            {
                elements.AddRange(selectedGameElements);
            }

            // The timeline's chips and date pickers sit in the charts band, outside every grid's
            // control bar, so the controller would never reach them otherwise.
            foreach (var picker in VisualTreeHelpers.FindVisualChildren<Controls.TimeWindowPicker>(this))
            {
                if (picker.IsVisible)
                {
                    elements.AddRange(picker.GetControllerElements());
                }
            }

            elements.AddRange(GetVisibleControllerElements(ClearGameSelectionButton));
            if (elements.Count > 0)
            {
                return elements;
            }

            return GetVisibleControllerElements(ClearGameSelectionButton);
        }

        private static IList<UIElement> GetVisibleControllerElements(params UIElement[] elements)
        {
            return elements
                .Where(IsControllerElementAvailable)
                .ToList();
        }

        private static bool IsControllerElementAvailable(UIElement element)
        {
            if (element == null || !element.IsVisible || !element.IsEnabled)
            {
                return false;
            }

            if (element is Button button &&
                ReferenceEquals(button.Style, button.TryFindResource("ClearSearchButtonStyle")))
            {
                return !string.IsNullOrEmpty(button.Tag as string);
            }

            return true;
        }

        private void GameSummaries_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (_viewModel == null) return;

            var grid = sender as DataGrid
                       ?? (sender as Controls.GameSummariesGridControl)?.InternalDataGrid
                       ?? GameSummariesGrid;
            if (grid == null) return;

            var hitTestResult = VisualTreeHelper.HitTest(grid, e.GetPosition(grid));
            if (hitTestResult == null) return;

            DependencyObject current = hitTestResult.VisualHit;
            while (current != null && !(current is DataGridRow))
            {
                current = VisualTreeHelper.GetParent(current);
            }

            if (current is DataGridRow row && row.IsSelected)
            {
                grid.SelectedItem = null;
                // Ensure the DataGrid clears any remaining selection state and keyboard focus
                try
                {
                    grid.UnselectAll();
                    Keyboard.ClearFocus();
                }
                catch
                {
                    // Best-effort: swallow any focus clearing errors to avoid breaking UI
                }
                _viewModel.ClearGameSelection();
                _lastSelectedOverviewGameId = null;
                e.Handled = true;
            }
        }

        private void GameSummaries_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_viewModel == null || !(sender is DataGrid grid)) return;

            if (grid.SelectedItem is GameSummaryItem item)
            {
                if (ShouldCommitOverviewSelectionFromSelectionChanged())
                {
                    CommitOverviewGameSelection(item);
                }
            }
            else
            {
                if (ShouldCommitOverviewSelectionFromSelectionChanged())
                {
                    _lastSelectedOverviewGameId = null;
                }
            }
        }

        private bool ShouldCommitOverviewSelectionFromSelectionChanged()
        {
            return !_committingOverviewSelection &&
                   (!IsFullscreenMode() ||
                    Mouse.LeftButton == MouseButtonState.Pressed);
        }

        private bool IsFullscreenMode()
        {
            try
            {
                return _playniteApi?.ApplicationInfo?.Mode == ApplicationMode.Fullscreen;
            }
            catch
            {
                return false;
            }
        }

        private void AchievementRow_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (sender is DataGridRow row && row.DataContext is AchievementDisplayItem item)
            {
                _viewModel?.RevealAchievementCommand?.Execute(item);
            }
        }

        private void DataGridRow_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e) =>
            DataGridRowInteraction.BeginRowRightClick(DataGridRowInteraction.ResolveRow(sender, e), e, ref _pendingRightClickRow);

        private void DataGridRow_PreviewMouseRightButtonUp(object sender, MouseButtonEventArgs e) =>
            DataGridRowInteraction.CompleteRowRightClick(DataGridRowInteraction.ResolveRow(sender, e), e, ref _pendingRightClickRow, row => OpenContextMenuForRow(row));

        private void DataGrid_Sorting(object sender, DataGridSortingEventArgs e)
        {
            if (_viewModel == null) return;
            e.Handled = true;

            var grid = sender as DataGrid;
            if (grid == null) return;

            if (TryHandleAdditiveSort(grid, e, ResetOverviewSortDirection))
            {
                return;
            }

            var sortAction = GameSummariesSortHelper.ResolveGridSortAction(
                e.Column?.SortMemberPath,
                _viewModel.OverviewSortPath,
                _viewModel.OverviewSortDirection,
                _settings?.Persisted,
                GameSummariesSortSurface.Overview,
                e);
            if (sortAction.Kind == GameSummariesGridSortActionKind.None)
            {
                return;
            }

            if (sortAction.Kind == GameSummariesGridSortActionKind.ResetToDefault)
            {
                _viewModel.ApplyDefaultOverviewSort();
            }
            else if (sortAction.Direction.HasValue)
            {
                _viewModel.SortDataGrid(grid, sortAction.SortMemberPath, sortAction.Direction.Value);
            }

            ResetOverviewSortDirection();
        }

        private void GameAchievementsGrid_Sorting(object sender, DataGridSortingEventArgs e)
        {
            if (_viewModel == null) return;
            e.Handled = true;

            var grid = GameAchievementsGrid?.InternalDataGrid;
            if (grid == null) return;

            if (TryHandleAdditiveSort(grid, e, ResetAchievementsSortDirection))
            {
                return;
            }

            var sortAction = AchievementSortHelper.ResolveGridSortAction(
                e.Column?.SortMemberPath,
                _viewModel.SelectedGameSortPath,
                _viewModel.SelectedGameSortDirection,
                _settings?.Persisted,
                AchievementSortSurface.OverviewSelectedGame,
                e.Column?.SortDirection,
                e);
            if (sortAction.Kind == AchievementGridSortActionKind.None)
            {
                return;
            }

            if (sortAction.Kind == AchievementGridSortActionKind.ResetToDefault)
            {
                _viewModel.ApplyDefaultSelectedGameSort();
                ClearAchievementsSortIndicators();
                return;
            }
            else if (sortAction.Direction.HasValue)
            {
                _viewModel.SortDataGrid(grid, sortAction.SortMemberPath, sortAction.Direction.Value);
            }

            ResetAchievementsSortDirection();
        }

        private void AchievementDataGrid_Sorting(object sender, DataGridSortingEventArgs e)
        {
            if (_viewModel == null) return;
            e.Handled = true;

            var control = sender as Controls.AchievementDataGridControl;
            var grid = control?.InternalDataGrid;
            if (grid == null) return;

            if (TryHandleAdditiveSort(grid, e, ResetRecentAchievementsSortDirection))
            {
                return;
            }

            var sortAction = AchievementSortHelper.ResolveGridSortAction(
                e.Column?.SortMemberPath,
                _viewModel.RecentSortPath,
                _viewModel.RecentSortDirection,
                _settings?.Persisted,
                AchievementSortSurface.OverviewRecentAchievements,
                e.Column?.SortDirection,
                e);
            if (sortAction.Kind == AchievementGridSortActionKind.None)
            {
                return;
            }

            if (sortAction.Kind == AchievementGridSortActionKind.ResetToDefault)
            {
                _viewModel.ApplyDefaultRecentSort();
            }
            else if (sortAction.Direction.HasValue)
            {
                _viewModel.SortDataGrid(grid, sortAction.SortMemberPath, sortAction.Direction.Value);
            }

            ResetRecentAchievementsSortDirection();
        }

        private void AllAchievementsDataGrid_Sorting(object sender, DataGridSortingEventArgs e)
        {
            if (_viewModel == null) return;
            e.Handled = true;

            var grid = SidebarAllAchievementsDataGrid?.InternalDataGrid;
            if (grid == null) return;

            if (TryHandleAdditiveSort(grid, e, ResetSidebarAllAchievementsSortDirection))
            {
                return;
            }

            var sortAction = AchievementSortHelper.ResolveGridSortAction(
                e.Column?.SortMemberPath,
                _viewModel.SidebarAllSortPath,
                _viewModel.SidebarAllSortDirection,
                _settings?.Persisted,
                AchievementSortSurface.AchievementDataGrid,
                e.Column?.SortDirection);
            if (sortAction.Kind == AchievementGridSortActionKind.None)
            {
                return;
            }

            if (sortAction.Kind == AchievementGridSortActionKind.ResetToDefault)
            {
                _viewModel.ApplyDefaultSidebarAllSort();
            }
            else if (sortAction.Direction.HasValue)
            {
                _viewModel.SortDataGrid(grid, sortAction.SortMemberPath, sortAction.Direction.Value);
            }

            ResetSidebarAllAchievementsSortDirection();
        }

        private bool TryHandleAdditiveSort(
            DataGrid grid,
            DataGridSortingEventArgs e,
            Action resetIndicators)
        {
            if ((Keyboard.Modifiers & ModifierKeys.Control) != ModifierKeys.Control ||
                grid == null ||
                string.IsNullOrWhiteSpace(e?.Column?.SortMemberPath))
            {
                return false;
            }

            e.Handled = true;
            var direction = e.Column.SortDirection == ListSortDirection.Ascending
                ? ListSortDirection.Descending
                : ListSortDirection.Ascending;
            e.Column.SortDirection = direction;
            _viewModel.SortDataGrid(
                grid,
                e.Column.SortMemberPath,
                direction,
                isAdditive: true);
            resetIndicators?.Invoke();
            return true;
        }

        // The mini-showcase is part of the Overview sub-view, so it is built with the control
        // and lives as long as it does.
        private void CreateMiniShowcase()
        {
            _miniShowcase = new ShowcaseControl(
                _viewModel,
                _settings,
                new OverviewMiniShowcaseHost(_viewModel, _settings, _persistSettingsForUi),
                _playniteApi,
                ownsHost: true);
            MiniShowcaseHost.Content = _miniShowcase;
            MiniShowcaseHost.AddHandler(
                ShowcaseWidgetControl.LinkedClickEvent,
                new ShowcaseLinkedClickEventHandler(MiniShowcase_LinkedClick));
            ApplyMiniShowcaseLayoutState();
        }

        // Visibility is the main settings toggle alone: an empty strip stays, so its right-click
        // menu can still open the editor.
        private void ApplyMiniShowcaseLayoutState()
        {
            var persisted = _settings?.Persisted;
            if (persisted == null || MiniShowcaseStrip == null)
            {
                return;
            }

            MiniShowcaseStrip.Visibility = persisted.ShowOverviewMiniShowcase ? Visibility.Visible : Visibility.Collapsed;
            MiniShowcaseHost.Height = persisted.OverviewMiniShowcaseHeight;
            if (!persisted.ShowOverviewMiniShowcase && _miniShowcase != null)
            {
                _miniShowcase.IsEditing = false;
            }
        }

        private void MiniShowcase_LinkedClick(object sender, ShowcaseLinkedClickEventArgs e)
        {
            e.Handled = true;
            // Tracing only: the grids and widgets this click re-filters lay out and plot in later
            // dispatcher passes, which no scope around the handler would cover.
            if (Common.PerfScope.PerfTracingEnabled)
            {
                Common.DispatcherOperationProbe.Arm(_logger, "overview-linked-click", TimeSpan.FromSeconds(2));
            }

            if (e.Span.HasValue)
            {
                _viewModel?.ToggleUnlockSpanFilter(e.Span.Value);
            }
            else if (e.PieMode.HasValue)
            {
                _viewModel?.ApplyLinkedSliceClick(e.PieMode.Value, e.SliceKey);
            }
        }

        #endregion

        #region Overview Layout Persistence

        private void ApplyOverviewColumnRatio()
        {
            var ratio = _settings?.Persisted?.OverviewLeftColumnRatio
                ?? PersistedSettings.DefaultOverviewLeftColumnRatio;

            SetOverviewColumnRatio(ratio);
        }

        private void OverviewGridSplitter_DragCompleted(object sender, DragCompletedEventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(PersistOverviewColumnRatio), DispatcherPriority.Background);
        }

        private void PersistOverviewColumnRatio()
        {
            if (_settings?.Persisted == null || !TryGetOverviewColumnRatio(out var ratio))
            {
                return;
            }

            ratio = NormalizeOverviewColumnRatio(ratio);
            if (Math.Abs(_settings.Persisted.OverviewLeftColumnRatio - ratio) <= OverviewColumnRatioChangeThreshold)
            {
                SetOverviewColumnRatio(ratio);
                return;
            }

            _settings.Persisted.OverviewLeftColumnRatio = ratio;
            SetOverviewColumnRatio(_settings.Persisted.OverviewLeftColumnRatio);
            SaveSettings();
        }

        private bool TryGetOverviewColumnRatio(out double ratio)
        {
            ratio = PersistedSettings.DefaultOverviewLeftColumnRatio;

            var left = OverviewLeftColumn?.ActualWidth ?? 0;
            var right = OverviewRightColumn?.ActualWidth ?? 0;
            if (!ColumnWidthNormalization.IsValidWidth(left) || !ColumnWidthNormalization.IsValidWidth(right))
            {
                return false;
            }

            var combined = left + right;
            if (!ColumnWidthNormalization.IsValidWidth(combined))
            {
                return false;
            }

            ratio = left / combined;
            return IsValidOverviewColumnRatio(ratio);
        }

        private void SetOverviewColumnRatio(double ratio)
        {
            if (OverviewLeftColumn == null || OverviewRightColumn == null)
            {
                return;
            }

            ratio = NormalizeOverviewColumnRatio(ratio);
            OverviewLeftColumn.Width = new GridLength(ratio, GridUnitType.Star);
            OverviewRightColumn.Width = new GridLength(1d - ratio, GridUnitType.Star);
        }

        private static double NormalizeOverviewColumnRatio(double ratio)
        {
            if (!IsValidOverviewColumnRatio(ratio))
            {
                return PersistedSettings.DefaultOverviewLeftColumnRatio;
            }

            return Math.Max(
                PersistedSettings.MinOverviewLeftColumnRatio,
                Math.Min(PersistedSettings.MaxOverviewLeftColumnRatio, ratio));
        }

        private static bool IsValidOverviewColumnRatio(double ratio)
        {
            return !double.IsNaN(ratio) && !double.IsInfinity(ratio) && ratio > 0d && ratio < 1d;
        }

        #endregion

        #region Score Card Context Menu

        private void ScoreCard_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (!(sender is FrameworkElement card))
            {
                return;
            }

            var second = ReferenceEquals(card, ScoreCard2Control);
            var menu = new ContextMenu();
            menu.Items.Add(GameRowContextMenuBuilder.CreateMenuItem(
                this,
                "LOCPlayAch_Showcase_WidgetSettings",
                () => OpenScoreCardSettings(second)));
            ContextMenuStyleHelper.ApplyAchievementContextMenuStyle(this, menu);
            menu.PlacementTarget = card;
            menu.IsOpen = true;
            e.Handled = true;
        }

        /// <summary>
        /// Edits one header card's options in the showcase widget settings dialog, without the
        /// title and history rows the header has no use for. The dialog gets the stored card itself,
        /// as the Showcase page's dialog gets its widget, so a type change shows on the header at
        /// once and its filters list the new type's games; cancelling puts the type back. Saving
        /// replaces the stored card with a copy, which raises the change the view model reapplies
        /// the cards from.
        /// </summary>
        private void OpenScoreCardSettings(bool second)
        {
            var persisted = _settings?.Persisted;
            var card = second ? persisted?.OverviewScoreCard2 : persisted?.OverviewScoreCard1;
            if (card == null ||
                !ShowcaseWidgetSettingsDialog.Show(card, linked: true, overviewHeaderCard: true))
            {
                return;
            }

            if (second)
            {
                persisted.OverviewScoreCard2 = card.Clone();
            }
            else
            {
                persisted.OverviewScoreCard1 = card.Clone();
            }

            _persistSettingsForUi();
        }

        #endregion

        #region Row Context Menu

        private bool OpenContextMenuForRow(DataGridRow row, bool useControllerPlacement = false)
        {
            if (row == null || !row.IsLoaded || row.DataContext == null) return false;

            var menu = BuildRowContextMenu(row.DataContext, row);
            if (menu == null || menu.Items.Count == 0) return false;

            ContextMenuStyleHelper.ApplyAchievementContextMenuStyle(this, menu);
            row.ContextMenu = menu;
            if (useControllerPlacement)
            {
                return FullscreenControllerNavigationService.OpenContextMenu(row, menu);
            }

            menu.PlacementTarget = row;
            menu.IsOpen = true;
            return true;
        }

        private ContextMenu BuildRowContextMenu(object data, DependencyObject menuSource = null)
        {
            if (data is GameSummaryItem) return BuildGameMenu(data, menuSource);
            if (data is AchievementDisplayItem || data is RecentAchievementItem) return BuildAchievementMenu(data, menuSource);
            return null;
        }

        private ContextMenu BuildGameMenu(object data, DependencyObject menuSource = null)
        {
            return GameRowContextMenuBuilder.BuildGameMenu(
                data,
                this,
                _viewModel?.RefreshSingleGameCommand,
                _viewModel?.OpenGameInLibraryCommand,
                gameId => PlayniteAchievementsPlugin.Instance?.OpenManageAchievementsView(gameId),
                _playniteApi,
                _achievementOverridesService,
                _logger,
                includeViewCaptures: true,
                menuSource: menuSource);
        }

        private ContextMenu BuildAchievementMenu(object data, DependencyObject menuSource = null)
        {
            var menu = new ContextMenu();
            GameRowContextMenuBuilder.TryGetGameId(data, out var achievementGameId);
            // Open > Overview selects the row's game here, so it is left out on that game's own rows.
            Action openInOverview = data is RecentAchievementItem || !IsCurrentGame(data)
                ? () => GameRowContextMenuBuilder.ExecuteCommand(_viewModel?.OpenGameInOverviewCommand, data)
                : (Action)null;
            menu.Items.Add(GameRowContextMenuBuilder.CreateOpenMenu(
                this,
                achievementGameId,
                () => GameRowContextMenuBuilder.ExecuteCommand(_viewModel?.OpenGameInLibraryCommand, data),
                _playniteApi,
                _logger,
                openInOverview));
            if (achievementGameId != Guid.Empty)
            {
                menu.Items.Add(GameRowContextMenuBuilder.CreateMenuItem(this, "LOCPlayAch_Common_View",
                    () => PlayniteAchievementsPlugin.Instance?.OpenViewAchievementsWindow(achievementGameId)));
            }
            AchievementRowOptionsMenuBuilder.AppendAchievementOptions(
                menu,
                data,
                this,
                RefreshView,
                includeViewCaptures: true,
                onGoalChanged: () => _viewModel?.ReapplyGoalOrder() == true,
                onCapstoneChanged: apiName => _viewModel?.ApplyCapstone(apiName) == true,
                menuSource: menuSource);
            return menu;
        }

        private bool IsCurrentGame(object data)
        {
            if (_viewModel?.SelectedGame?.PlayniteGameId.HasValue != true) return false;
            if (!GameRowContextMenuBuilder.TryGetGameId(data, out var rowGameId)) return false;
            return rowGameId == _viewModel.SelectedGame.PlayniteGameId.Value;
        }

        #endregion

        #region Sort and Scroll Reset

        private void ResetAchievementsScrollPosition()
        {
            var grid = GameAchievementsGrid?.InternalDataGrid;
            if (grid == null) return;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                var g = GameAchievementsGrid?.InternalDataGrid;
                if (g == null) return;
                g.SelectedIndex = -1;
                if (g.Items.Count > 0)
                    g.ScrollIntoView(g.Items[0]);
                if (VisualTreeHelpers.FindVisualChild<ScrollViewer>(g) is ScrollViewer sv)
                    sv.ScrollToTop();
            }), DispatcherPriority.Loaded);
        }

        private void ClearAchievementsSortIndicators()
        {
            var grid = GameAchievementsGrid?.InternalDataGrid;
            if (grid != null)
            {
                foreach (var c in grid.Columns) c.SortDirection = null;
            }

            GameAchievementsGrid?.SetSortIndicator(null, null);
        }

        private void ResetAchievementsSortDirection()
        {
            var grid = GameAchievementsGrid?.InternalDataGrid;
            if (grid == null) return;
            foreach (var c in grid.Columns) c.SortDirection = null;

            if (_viewModel?.IsGameSelected != true)
            {
                GameAchievementsGrid?.SetSortIndicator(null, null);
                return;
            }

            AchievementSortHelper.ApplySortIndicator(
                _viewModel.SelectedGameSortPath,
                _viewModel.SelectedGameSortDirection,
                _settings?.Persisted,
                AchievementSortSurface.OverviewSelectedGame,
                (sortPath, sortDirection) => GameAchievementsGrid?.SetSortIndicator(sortPath, sortDirection));
            ApplySecondarySortIndicators(grid, _viewModel.SelectedGameSecondarySorts);
        }

        private void ResetOverviewSortDirection()
        {
            if (GameSummariesGridControl == null)
            {
                return;
            }

            GameSummariesSortHelper.ApplySortIndicator(
                _viewModel?.OverviewSortPath,
                _viewModel?.OverviewSortDirection,
                _settings?.Persisted,
                (sortPath, sortDirection) => GameSummariesGridControl.SetSortIndicator(sortPath, sortDirection));
            ApplySecondarySortIndicators(
                GameSummariesGrid,
                _viewModel?.OverviewSecondarySorts);
        }

        private void ResetRecentAchievementsSortDirection()
        {
            AchievementSortHelper.ApplySortIndicator(
                _viewModel?.RecentSortPath,
                _viewModel?.RecentSortDirection,
                _settings?.Persisted,
                AchievementSortSurface.OverviewRecentAchievements,
                (sortPath, sortDirection) => RecentAchievementsDataGrid?.SetSortIndicator(sortPath, sortDirection));
            ApplySecondarySortIndicators(
                RecentAchievementsDataGrid?.InternalDataGrid,
                _viewModel?.RecentSecondarySorts);
        }

        private void ResetSidebarAllAchievementsSortDirection()
        {
            AchievementSortHelper.ApplySortIndicator(
                _viewModel?.SidebarAllSortPath,
                _viewModel?.SidebarAllSortDirection,
                _settings?.Persisted,
                AchievementSortSurface.AchievementDataGrid,
                (sortPath, sortDirection) => SidebarAllAchievementsDataGrid?.SetSortIndicator(sortPath, sortDirection));
            ApplySecondarySortIndicators(
                SidebarAllAchievementsDataGrid?.InternalDataGrid,
                _viewModel?.SidebarAllSecondarySorts);
        }

        private static void ApplySecondarySortIndicators(
            DataGrid grid,
            IReadOnlyList<(string Path, ListSortDirection Direction)> secondaries)
        {
            if (grid?.Columns == null || secondaries == null)
            {
                return;
            }

            foreach (var secondary in secondaries)
            {
                var column = grid.Columns.FirstOrDefault(candidate =>
                    string.Equals(
                        candidate?.SortMemberPath,
                        secondary.Path,
                        StringComparison.Ordinal));
                if (column != null)
                {
                    column.SortDirection = secondary.Direction;
                }
            }
        }

        private void ResetRecentAchievementsToDefaultSort()
        {
            if (_viewModel == null || RecentAchievementsDataGrid == null) return;

            if (!IsRecentDefaultSortApplied())
            {
                _viewModel.ApplyDefaultRecentSort();
            }

            ResetRecentAchievementsSortDirection();
        }

        private bool IsRecentDefaultSortApplied()
        {
            return string.IsNullOrWhiteSpace(_viewModel?.RecentSortPath);
        }

        #endregion

        private void SaveSettings()
        {
            try
            {
                PlayniteAchievementsPlugin.Instance?.SavePluginSettings(_settings);
            }
            catch (Exception ex)
            {
                _logger?.Warn(ex, "Failed to save overview settings.");
            }
        }
    }
}



