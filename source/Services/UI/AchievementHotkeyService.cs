using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using Playnite.SDK;
using PlayniteAchievements.Models;
using PlayniteAchievements.Models.Settings;
using PlayniteAchievements.Services.UI.Controller;

namespace PlayniteAchievements.Services.UI
{
    internal sealed class AchievementHotkeyService : IDisposable
    {
        private const int ViewAchievementsHotkeyId = 0x504101;
        private const int ManageAchievementsHotkeyId = 0x504102;
        private const int OverviewHotkeyId = 0x504103;
        private const int TestUnlockHotkeyId = 0x504104;
        private const int OpenSettingsHotkeyId = 0x504105;
        private const int WmHotkey = 0x0312;
        private const uint ModAlt = 0x0001;
        private const uint ModControl = 0x0002;
        private const uint ModShift = 0x0004;
        private const uint ModWin = 0x0008;
        private const uint ModNoRepeat = 0x4000;
        private const int WsExToolWindow = 0x00000080;
        private static readonly IntPtr HwndMessage = new IntPtr(-3);

        private readonly IPlayniteAPI _api;
        private readonly PlayniteAchievementsSettings _settings;
        private readonly AchievementHotkeyTargetResolver _targetResolver;
        private readonly ILogger _logger;
        private readonly Action<Guid> _toggleViewAchievementsWindow;
        private readonly Action<Guid> _toggleManageAchievementsWindow;
        private readonly Action _toggleOverviewWindow;
        private readonly Action _openSettings;
        private readonly Func<bool> _tryFlipCategoryMode;
        private readonly Func<bool> _tryRefreshFocusedView;
        private readonly Action<Guid> _fireTestUnlock;
        private readonly Action _toggleWorkshopWindow;
        private readonly Action _toggleAchievementEditorWindow;
        private readonly Dictionary<int, AchievementHotkeyAction> _registeredGlobalHotkeys =
            new Dictionary<int, AchievementHotkeyAction>();

        private bool _started;
        private bool _disposed;
        private HwndSource _globalHotkeySource;
        private IntPtr _globalHotkeyWindowHandle = IntPtr.Zero;
        private AchievementHotkeyGesture _viewGesture = AchievementHotkeyGesture.Empty;
        private AchievementHotkeyGesture _manageGesture = AchievementHotkeyGesture.Empty;
        private AchievementHotkeyGesture _overviewGesture = AchievementHotkeyGesture.Empty;
        private AchievementHotkeyGesture _openSettingsGesture = AchievementHotkeyGesture.Empty;
        private AchievementHotkeyGesture _categoryModeGesture = AchievementHotkeyGesture.Empty;
        private AchievementHotkeyGesture _testUnlockGesture = AchievementHotkeyGesture.Empty;
        private AchievementHotkeyGesture _workshopGesture = AchievementHotkeyGesture.Empty;
        private AchievementHotkeyGesture _achievementEditorGesture = AchievementHotkeyGesture.Empty;
        private readonly List<KeyValuePair<AchievementHotkeyAction, ControllerHotkeyGesture>> _controllerBindings =
            new List<KeyValuePair<AchievementHotkeyAction, ControllerHotkeyGesture>>();
        private ControllerHotkeyGesture _controllerCategoryModeGesture = ControllerHotkeyGesture.Empty;
        private IDisposable _controllerLease;
        private AchievementHotkeyAction? _lastHandledAction;
        private DateTime _lastHandledAtUtc;
        private string _lastGlobalRegistrationFailureSignature;

        public AchievementHotkeyService(
            IPlayniteAPI api,
            PlayniteAchievementsSettings settings,
            AchievementHotkeyTargetResolver targetResolver,
            ILogger logger,
            Action<Guid> toggleViewAchievementsWindow,
            Action<Guid> toggleManageAchievementsWindow,
            Action toggleOverviewWindow,
            Action openSettings = null,
            Func<bool> tryFlipCategoryMode = null,
            Func<bool> tryRefreshFocusedView = null,
            Action<Guid> fireTestUnlock = null,
            Action toggleWorkshopWindow = null,
            Action toggleAchievementEditorWindow = null)
        {
            _api = api;
            _settings = settings;
            _targetResolver = targetResolver ?? throw new ArgumentNullException(nameof(targetResolver));
            _logger = logger;
            _toggleViewAchievementsWindow = toggleViewAchievementsWindow ?? throw new ArgumentNullException(nameof(toggleViewAchievementsWindow));
            _toggleManageAchievementsWindow = toggleManageAchievementsWindow ?? throw new ArgumentNullException(nameof(toggleManageAchievementsWindow));
            _toggleOverviewWindow = toggleOverviewWindow ?? throw new ArgumentNullException(nameof(toggleOverviewWindow));
            _openSettings = openSettings;
            _tryFlipCategoryMode = tryFlipCategoryMode;
            _tryRefreshFocusedView = tryRefreshFocusedView;
            _fireTestUnlock = fireTestUnlock;
            _toggleWorkshopWindow = toggleWorkshopWindow;
            _toggleAchievementEditorWindow = toggleAchievementEditorWindow;
            ControllerInputPoller.Shared.Logger = logger;
        }

        private Dispatcher UiDispatcher =>
            _api?.MainView?.UIDispatcher ?? Application.Current?.Dispatcher ?? Dispatcher.CurrentDispatcher;

        public void Start()
        {
            if (_disposed || _started)
            {
                return;
            }

            UiDispatcher.BeginInvoke(new Action(() =>
            {
                if (_disposed || _started)
                {
                    return;
                }

                _started = true;
                InputManager.Current.PreProcessInput += OnPreProcessInput;
                RefreshConfigurationCore();
            }), DispatcherPriority.Normal);
        }

        public void RefreshConfiguration()
        {
            if (_disposed)
            {
                return;
            }

            UiDispatcher.BeginInvoke(new Action(RefreshConfigurationCore), DispatcherPriority.Normal);
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;

            try
            {
                UiDispatcher.Invoke(new Action(() =>
                {
                    if (_started)
                    {
                        InputManager.Current.PreProcessInput -= OnPreProcessInput;
                    }

                    UnregisterGlobalHotkeys(disposeSink: true);
                    ReleaseControllerLease();
                    _started = false;
                }), DispatcherPriority.Normal);
            }
            catch (Exception ex)
            {
                _logger?.Debug(ex, "Failed to dispose achievement hotkey service cleanly.");
            }
        }

        private void RefreshConfigurationCore()
        {
            if (_disposed)
            {
                return;
            }

            var persisted = _settings?.Persisted;

            // A hotkey whose individual enable flag is off resolves to an empty gesture, so every
            // downstream IsEmpty check (global registration and in-app resolution) skips it without
            // any extra gating. The master EnableAchievementHotkeys switch is enforced separately.
            _viewGesture = ResolveGesture(persisted?.EnableViewAchievementsHotkey, persisted?.ViewAchievementsHotkey);
            _manageGesture = ResolveGesture(persisted?.EnableManageAchievementsHotkey, persisted?.ManageAchievementsHotkey);
            _overviewGesture = ResolveGesture(persisted?.EnableOverviewHotkey, persisted?.OverviewHotkey);
            _openSettingsGesture = ResolveGesture(persisted?.EnableOpenSettingsHotkey, persisted?.OpenSettingsHotkey);
            _categoryModeGesture = ResolveGesture(persisted?.EnableCategoryModeHotkey, persisted?.CategoryModeHotkey);
            _testUnlockGesture = ResolveGesture(persisted?.EnableTestUnlockHotkey, persisted?.TestUnlockHotkey);
            _workshopGesture = ResolveGesture(persisted?.EnableWorkshopHotkey, persisted?.WorkshopHotkey);
            _achievementEditorGesture = ResolveGesture(persisted?.EnableAchievementEditorHotkey, persisted?.AchievementEditorHotkey);

            RefreshControllerConfiguration(persisted);

            var enableGlobalHotkeys = persisted?.EnableAchievementHotkeys == true &&
                                      persisted.EnableGlobalAchievementHotkeys;

            _logger?.Debug(
                $"Refreshing achievement hotkeys. enabled={persisted?.EnableAchievementHotkeys == true}, global={enableGlobalHotkeys}, view='{_viewGesture}', manage='{_manageGesture}', overview='{_overviewGesture}', openSettings='{_openSettingsGesture}', categoryMode='{_categoryModeGesture}', testUnlock='{_testUnlockGesture}', workshop='{_workshopGesture}', achievementEditor='{_achievementEditorGesture}', sinkHandle={_globalHotkeyWindowHandle}");

            UnregisterGlobalHotkeys(disposeSink: !enableGlobalHotkeys);

            if (enableGlobalHotkeys)
            {
                RegisterGlobalHotkeys();
            }
            else
            {
                _lastGlobalRegistrationFailureSignature = null;
            }
        }

        private void RefreshControllerConfiguration(PersistedSettings persisted)
        {
            _controllerBindings.Clear();
            _controllerCategoryModeGesture = ControllerHotkeyGesture.Empty;

            if (persisted?.EnableControllerHotkeys == true)
            {
                AddControllerBinding(AchievementHotkeyAction.ViewAchievements, persisted.EnableViewAchievementsHotkey, persisted.ViewAchievementsControllerHotkey);
                AddControllerBinding(AchievementHotkeyAction.ManageAchievements, persisted.EnableManageAchievementsHotkey, persisted.ManageAchievementsControllerHotkey);
                AddControllerBinding(AchievementHotkeyAction.Overview, persisted.EnableOverviewHotkey, persisted.OverviewControllerHotkey);
                if (_openSettings != null)
                {
                    AddControllerBinding(AchievementHotkeyAction.OpenSettings, persisted.EnableOpenSettingsHotkey, persisted.OpenSettingsControllerHotkey);
                }

                if (_fireTestUnlock != null)
                {
                    AddControllerBinding(AchievementHotkeyAction.FireTestUnlock, persisted.EnableTestUnlockHotkey, persisted.TestUnlockControllerHotkey);
                }

                if (_toggleWorkshopWindow != null)
                {
                    AddControllerBinding(AchievementHotkeyAction.Workshop, persisted.EnableWorkshopHotkey, persisted.WorkshopControllerHotkey);
                }

                if (_toggleAchievementEditorWindow != null)
                {
                    AddControllerBinding(AchievementHotkeyAction.AchievementEditor, persisted.EnableAchievementEditorHotkey, persisted.AchievementEditorControllerHotkey);
                }

                _controllerCategoryModeGesture = ResolveControllerGesture(persisted.EnableCategoryModeHotkey, persisted.CategoryModeControllerHotkey);
            }

            // In desktop mode B backs out of windows, so the poller runs whenever the switch is on.
            var active = persisted?.EnableControllerHotkeys == true &&
                         (_controllerBindings.Count > 0 || !_controllerCategoryModeGesture.IsEmpty || !IsFullscreenMode());
            _logger?.Debug(
                $"Refreshing controller hotkeys. enabled={persisted?.EnableControllerHotkeys == true}, bindings={string.Join(", ", _controllerBindings.Select(binding => $"{binding.Key}='{binding.Value}'"))}, categoryMode='{_controllerCategoryModeGesture}'");

            if (active && _controllerLease == null)
            {
                _controllerLease = ControllerInputPoller.Shared.Subscribe(OnControllerStateChanged);
            }
            else if (!active)
            {
                ReleaseControllerLease();
            }
        }

        private void AddControllerBinding(AchievementHotkeyAction action, bool enabled, string text)
        {
            var gesture = ResolveControllerGesture(enabled, text);
            if (!gesture.IsEmpty)
            {
                _controllerBindings.Add(new KeyValuePair<AchievementHotkeyAction, ControllerHotkeyGesture>(action, gesture));
            }
        }

        private static ControllerHotkeyGesture ResolveControllerGesture(bool enabled, string text)
        {
            return enabled && ControllerHotkeyGesture.TryParse(text, out var gesture) && gesture != null
                ? gesture
                : ControllerHotkeyGesture.Empty;
        }

        private void ReleaseControllerLease()
        {
            _controllerLease?.Dispose();
            _controllerLease = null;
        }

        /// <summary>
        /// Runs on the poller thread. Only a button press can complete a chord; the match itself
        /// happens on the UI thread, which owns the bindings.
        /// </summary>
        private void OnControllerStateChanged(ControllerStateChange change)
        {
            if (_disposed || !ControllerChord.TryGetPressedChord(change, out var chord))
            {
                return;
            }

            UiDispatcher.BeginInvoke(new Action(() => HandleControllerChord(chord)), DispatcherPriority.Normal);
        }

        private void HandleControllerChord(ControllerHotkeyGesture chord)
        {
            try
            {
                var persisted = _settings?.Persisted;
                if (_disposed || persisted?.EnableControllerHotkeys != true)
                {
                    return;
                }

                var playniteFocused = IsPlayniteForeground();
                foreach (var binding in _controllerBindings)
                {
                    if (!binding.Value.Equals(chord))
                    {
                        continue;
                    }

                    // Same reach as the keyboard: the global toggle lets a combination work while a
                    // game has focus, except for the windows that are in-app only on the keyboard too.
                    var inAppOnly = binding.Key == AchievementHotkeyAction.Workshop ||
                                    binding.Key == AchievementHotkeyAction.AchievementEditor;
                    if (!playniteFocused && (inAppOnly || !persisted.EnableGlobalAchievementHotkeys))
                    {
                        return;
                    }

                    _logger?.Debug($"Controller hotkey '{chord}' matched action={binding.Key}.");
                    HandleAction(binding.Key);
                    return;
                }

                if (playniteFocused &&
                    !_controllerCategoryModeGesture.IsEmpty &&
                    _controllerCategoryModeGesture.Equals(chord))
                {
                    _tryFlipCategoryMode?.Invoke();
                    return;
                }

                // Fullscreen mode routes B through Playnite's own controller events.
                if (ControllerWindowBack.IsBackChord(chord) && !IsFullscreenMode())
                {
                    ControllerWindowBack.TrySendBack();
                }
            }
            catch (Exception ex)
            {
                _logger?.Debug(ex, "Failed to process controller hotkey input.");
            }
        }

        private bool IsFullscreenMode()
        {
            try
            {
                return _api?.ApplicationInfo?.Mode == ApplicationMode.Fullscreen;
            }
            catch
            {
                return false;
            }
        }

        private static readonly uint CurrentProcessId = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;

        private static bool IsPlayniteForeground()
        {
            var foreground = GetForegroundWindow();
            if (foreground == IntPtr.Zero)
            {
                return false;
            }

            GetWindowThreadProcessId(foreground, out var processId);
            return processId == CurrentProcessId;
        }

        private static AchievementHotkeyGesture ResolveGesture(bool? enabled, string text)
        {
            return enabled == true ? ParseGesture(text) : AchievementHotkeyGesture.Empty;
        }

        private static AchievementHotkeyGesture ParseGesture(string text)
        {
            return AchievementHotkeyGesture.TryParse(text, out var gesture) && gesture != null
                ? gesture
                : AchievementHotkeyGesture.Empty;
        }

        private void OnPreProcessInput(object sender, PreProcessInputEventArgs e)
        {
            if (_disposed ||
                e?.StagingItem?.Input is not KeyEventArgs keyArgs ||
                keyArgs.RoutedEvent != Keyboard.KeyDownEvent ||
                keyArgs.IsRepeat ||
                keyArgs.Handled)
            {
                return;
            }

            // This handler runs synchronously inside WPF's input pipeline. It must never let an
            // exception escape: the work below walks the live window/visual tree (focus scope,
            // active-view refresh, category-mode flip), which can throw while the tree is only
            // partially built during startup. An unhandled throw here corrupts the input pipeline
            // and permanently disables hotkeys for the rest of the session, so swallow and log.
            try
            {
                // Fixed F5 -> refresh, scoped to the plugin's own views via focus. Handled here
                // (before the routed KeyDown) so it preempts Playnite's F5 InputBinding. Independent
                // of the configurable achievement-hotkey feature and active even in a focused search box.
                if (GetEffectiveKey(keyArgs) == Key.F5 &&
                    Keyboard.Modifiers == ModifierKeys.None &&
                    _tryRefreshFocusedView?.Invoke() == true)
                {
                    keyArgs.Handled = true;
                    return;
                }

                if (_settings?.Persisted?.EnableAchievementHotkeys != true)
                {
                    return;
                }

                var key = GetEffectiveKey(keyArgs);
                if (!AchievementHotkeyGesture.TryCreate(key, Keyboard.Modifiers, out var gesture))
                {
                    return;
                }

                // Only typeable gestures (no Ctrl/Alt/Win modifier) are suppressed while a
                // text input has focus, so bare-letter shortcuts never fire mid-typing but
                // modified shortcuts keep working from any focused Playnite window.
                if ((gesture.Modifiers & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Windows)) == ModifierKeys.None &&
                    KeyboardFocusScope.IsTextInputFocused())
                {
                    return;
                }

                if (!TryResolveAction(gesture, out var action))
                {
                    // The category-mode gesture is scoped, not app-wide: it is handled synchronously
                    // so the key passes through untouched whenever the active window hosts no
                    // achievement grid whose category toggle is currently available.
                    if (!_categoryModeGesture.IsEmpty &&
                        gesture.Equals(_categoryModeGesture) &&
                        _tryFlipCategoryMode?.Invoke() == true)
                    {
                        keyArgs.Handled = true;
                    }

                    return;
                }

                keyArgs.Handled = true;
                DispatchAction(action);
            }
            catch (Exception ex)
            {
                _logger?.Debug(ex, "Failed to process achievement hotkey input; passing the key through.");
            }
        }

        private static Key GetEffectiveKey(KeyEventArgs keyArgs)
        {
            if (keyArgs == null)
            {
                return Key.None;
            }

            if (keyArgs.Key == Key.System)
            {
                return keyArgs.SystemKey;
            }

            if (keyArgs.Key == Key.ImeProcessed)
            {
                return keyArgs.ImeProcessedKey;
            }

            return keyArgs.Key;
        }

        private bool TryResolveAction(AchievementHotkeyGesture gesture, out AchievementHotkeyAction action)
        {
            action = AchievementHotkeyAction.ViewAchievements;
            if (gesture == null || gesture.IsEmpty)
            {
                return false;
            }

            if (!_viewGesture.IsEmpty && gesture.Equals(_viewGesture))
            {
                action = AchievementHotkeyAction.ViewAchievements;
                return true;
            }

            if (!_manageGesture.IsEmpty && gesture.Equals(_manageGesture))
            {
                action = AchievementHotkeyAction.ManageAchievements;
                return true;
            }

            if (!_overviewGesture.IsEmpty && gesture.Equals(_overviewGesture))
            {
                action = AchievementHotkeyAction.Overview;
                return true;
            }

            if (_openSettings != null && !_openSettingsGesture.IsEmpty && gesture.Equals(_openSettingsGesture))
            {
                action = AchievementHotkeyAction.OpenSettings;
                return true;
            }

            if (_fireTestUnlock != null && !_testUnlockGesture.IsEmpty && gesture.Equals(_testUnlockGesture))
            {
                action = AchievementHotkeyAction.FireTestUnlock;
                return true;
            }

            if (_toggleWorkshopWindow != null && !_workshopGesture.IsEmpty && gesture.Equals(_workshopGesture))
            {
                action = AchievementHotkeyAction.Workshop;
                return true;
            }

            if (_toggleAchievementEditorWindow != null && !_achievementEditorGesture.IsEmpty && gesture.Equals(_achievementEditorGesture))
            {
                action = AchievementHotkeyAction.AchievementEditor;
                return true;
            }

            return false;
        }

        private void DispatchAction(AchievementHotkeyAction action)
        {
            UiDispatcher.BeginInvoke(new Action(() => HandleAction(action)), DispatcherPriority.Normal);
        }

        private void HandleAction(AchievementHotkeyAction action)
        {
            var persisted = _settings?.Persisted;
            if (_disposed ||
                (persisted?.EnableAchievementHotkeys != true && persisted?.EnableControllerHotkeys != true))
            {
                return;
            }

            var now = DateTime.UtcNow;
            if (_lastHandledAction == action &&
                (now - _lastHandledAtUtc).TotalMilliseconds < 250)
            {
                return;
            }

            _lastHandledAction = action;
            _lastHandledAtUtc = now;

            if (action == AchievementHotkeyAction.Overview)
            {
                _toggleOverviewWindow();
                return;
            }

            if (action == AchievementHotkeyAction.OpenSettings)
            {
                _openSettings?.Invoke();
                return;
            }

            if (action == AchievementHotkeyAction.Workshop)
            {
                _toggleWorkshopWindow?.Invoke();
                return;
            }

            if (action == AchievementHotkeyAction.AchievementEditor)
            {
                _toggleAchievementEditorWindow?.Invoke();
                return;
            }

            if (action == AchievementHotkeyAction.FireTestUnlock)
            {
                // Only a genuinely running game scopes the fire to that game; with none running we
                // pass Guid.Empty so the monitor uses the library-wide most recent unlock (not the
                // merely-selected game). No "no target" prompt: the library-wide path resolves it.
                var running = _targetResolver.ResolveRunningGame();
                var hasRunningGame = running?.HasTarget == true;

                // Out of a game a retrigger has nowhere sensible to go: there is no gameplay to
                // capture, and its full-monitor screenshot would enter a game's collection as if it
                // were a real unlock. The test folder is the case where that is wanted, so it is
                // also what enables the shortcut here. Silent by design — the shortcut is global,
                // so a stray press outside a game should cost nothing.
                if (!hasRunningGame && !(_settings?.Persisted?.EnableCaptureTestFolder ?? false))
                {
                    _logger?.Debug(
                        "[Hotkey] Retrigger ignored: no game is running and the capture test folder is disabled.");
                    return;
                }

                _fireTestUnlock?.Invoke(hasRunningGame ? running.GameId : Guid.Empty);
                return;
            }

            var target = _targetResolver.Resolve();
            if (target?.HasTarget != true)
            {
                ShowNotification(
                    "PlayniteAchievements-Hotkey-NoTarget",
                    ResourceProvider.GetString("LOCPlayAch_Hotkeys_NoTarget"),
                    NotificationType.Info);
                return;
            }

            if (action == AchievementHotkeyAction.ViewAchievements)
            {
                _toggleViewAchievementsWindow(target.GameId);
            }
            else
            {
                _toggleManageAchievementsWindow(target.GameId);
            }
        }

        private void RegisterGlobalHotkeys()
        {
            if (!EnsureGlobalHotkeySink())
            {
                return;
            }

            var failedGestures = new List<string>();
            RegisterGlobalHotkey(ViewAchievementsHotkeyId, AchievementHotkeyAction.ViewAchievements, _viewGesture, failedGestures);
            RegisterGlobalHotkey(ManageAchievementsHotkeyId, AchievementHotkeyAction.ManageAchievements, _manageGesture, failedGestures);
            RegisterGlobalHotkey(OverviewHotkeyId, AchievementHotkeyAction.Overview, _overviewGesture, failedGestures);
            if (_openSettings != null)
            {
                RegisterGlobalHotkey(OpenSettingsHotkeyId, AchievementHotkeyAction.OpenSettings, _openSettingsGesture, failedGestures);
            }

            RegisterGlobalHotkey(TestUnlockHotkeyId, AchievementHotkeyAction.FireTestUnlock, _testUnlockGesture, failedGestures);
            ShowGlobalRegistrationFailureNotification(failedGestures);
        }

        private bool EnsureGlobalHotkeySink()
        {
            if (_globalHotkeySource != null &&
                _globalHotkeyWindowHandle != IntPtr.Zero)
            {
                return true;
            }

            try
            {
                var parameters = new HwndSourceParameters("PlayniteAchievementsHotkeySink")
                {
                    Width = 0,
                    Height = 0,
                    ParentWindow = HwndMessage,
                    WindowStyle = 0,
                    ExtendedWindowStyle = WsExToolWindow
                };

                _globalHotkeySource = new HwndSource(parameters);
                _globalHotkeyWindowHandle = _globalHotkeySource.Handle;
                if (_globalHotkeyWindowHandle == IntPtr.Zero)
                {
                    _logger?.Warn("Could not register achievement global hotkeys because the hotkey sink handle is unavailable.");
                    _globalHotkeySource.Dispose();
                    _globalHotkeySource = null;
                    return false;
                }

                _globalHotkeySource.AddHook(WndProc);
                _logger?.Debug($"Created achievement global hotkey message sink. handle={_globalHotkeyWindowHandle}");
                return true;
            }
            catch (Exception ex)
            {
                _logger?.Warn(ex, "Failed to create achievement global hotkey sink.");
                _globalHotkeySource = null;
                _globalHotkeyWindowHandle = IntPtr.Zero;
                return false;
            }
        }

        private void RegisterGlobalHotkey(
            int id,
            AchievementHotkeyAction action,
            AchievementHotkeyGesture gesture,
            ICollection<string> failedGestures)
        {
            if (gesture == null || gesture.IsEmpty || !gesture.CanRegisterGlobally)
            {
                return;
            }

            var modifiers = ToNativeModifiers(gesture.Modifiers) | ModNoRepeat;
            var virtualKey = (uint)KeyInterop.VirtualKeyFromKey(gesture.Key);
            if (virtualKey == 0)
            {
                return;
            }

            if (RegisterHotKey(_globalHotkeyWindowHandle, id, modifiers, virtualKey))
            {
                _registeredGlobalHotkeys[id] = action;
                _logger?.Debug($"Registered global achievement hotkey '{gesture}' for action={action}, id={id}, sinkHandle={_globalHotkeyWindowHandle}.");
                return;
            }

            var errorCode = Marshal.GetLastWin32Error();
            _logger?.Warn($"Failed to register global achievement hotkey '{gesture}' (Win32 error {errorCode}).");
            failedGestures?.Add(gesture.ToString());
        }

        private void ShowGlobalRegistrationFailureNotification(IReadOnlyCollection<string> failedGestures)
        {
            if (failedGestures == null || failedGestures.Count == 0)
            {
                _lastGlobalRegistrationFailureSignature = null;
                return;
            }

            var gestures = failedGestures
                .Where(gesture => !string.IsNullOrWhiteSpace(gesture))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(gesture => gesture, StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (gestures.Count == 0)
            {
                _lastGlobalRegistrationFailureSignature = null;
                return;
            }

            var signature = string.Join("|", gestures);
            if (string.Equals(signature, _lastGlobalRegistrationFailureSignature, StringComparison.Ordinal))
            {
                return;
            }

            _lastGlobalRegistrationFailureSignature = signature;
            var displayText = string.Join(", ", gestures);
            var messageFormat = ResourceProvider.GetString("LOCPlayAch_Hotkeys_GlobalRegistrationFailed");
            if (string.IsNullOrWhiteSpace(messageFormat))
            {
                messageFormat = "Global shortcut unavailable: {0}. Another app may already be using the same key.";
            }

            ShowNotification(
                "PlayniteAchievements-Hotkey-GlobalFailed",
                string.Format(messageFormat, displayText),
                NotificationType.Error);
        }

        private void UnregisterGlobalHotkeys(bool disposeSink)
        {
            foreach (var id in _registeredGlobalHotkeys.Keys.ToList())
            {
                try
                {
                    if (_globalHotkeyWindowHandle != IntPtr.Zero)
                    {
                        UnregisterHotKey(_globalHotkeyWindowHandle, id);
                    }
                }
                catch (Exception ex)
                {
                    _logger?.Debug(ex, $"Failed to unregister achievement global hotkey id={id}.");
                }
            }

            _registeredGlobalHotkeys.Clear();

            if (!disposeSink)
            {
                _logger?.Debug($"Unregistered achievement global hotkeys; kept sinkHandle={_globalHotkeyWindowHandle}.");
                return;
            }

            try
            {
                _globalHotkeySource?.RemoveHook(WndProc);
                _globalHotkeySource?.Dispose();
            }
            catch
            {
            }

            _globalHotkeySource = null;
            _globalHotkeyWindowHandle = IntPtr.Zero;
            _logger?.Debug("Disposed achievement global hotkey message sink.");
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg != WmHotkey)
            {
                return IntPtr.Zero;
            }

            var id = wParam.ToInt32();
            if (_registeredGlobalHotkeys.TryGetValue(id, out var action))
            {
                handled = true;
                _logger?.Debug($"Received global achievement hotkey id={id}, action={action}.");
                DispatchAction(action);
            }

            return IntPtr.Zero;
        }

        private void ShowNotification(string id, string message, NotificationType type)
        {
            try
            {
                _logger?.Debug($"Showing achievement hotkey notification id='{id}', type={type}, message='{message}'");
                var title = ResourceProvider.GetString("LOCPlayAch_Title_PluginName");
                _api?.Notifications?.Add(new NotificationMessage(
                    id,
                    $"{title}\n{message}",
                    type));
            }
            catch (Exception ex)
            {
                _logger?.Debug(ex, "Failed to show achievement hotkey notification.");
            }
        }

        private static uint ToNativeModifiers(ModifierKeys modifiers)
        {
            uint result = 0;
            if (modifiers.HasFlag(ModifierKeys.Control))
            {
                result |= ModControl;
            }
            if (modifiers.HasFlag(ModifierKeys.Alt))
            {
                result |= ModAlt;
            }
            if (modifiers.HasFlag(ModifierKeys.Shift))
            {
                result |= ModShift;
            }
            if (modifiers.HasFlag(ModifierKeys.Windows))
            {
                result |= ModWin;
            }

            return result;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

        private enum AchievementHotkeyAction
        {
            ViewAchievements,
            ManageAchievements,
            Overview,

            OpenSettings,

            // Fires the full notification flow for the running game's last-earned achievement.
            FireTestUnlock,

            // Opens, focuses, or closes the Workshop window. In-app only: no global registration.
            Workshop,

            // Opens, focuses, or closes the Achievement Editor window. In-app only: no global registration.
            AchievementEditor
        }
    }
}
