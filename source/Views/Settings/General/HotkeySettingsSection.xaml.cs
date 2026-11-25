using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Playnite.SDK;
using PlayniteAchievements.Models;
using PlayniteAchievements.Models.Settings;
using PlayniteAchievements.Services.UI.Controller;

namespace PlayniteAchievements.Views.Settings.General
{
    /// <summary>
    /// General settings: Hotkeys section. Hosts the hotkey enable toggles and the capture
    /// buttons that write captured gestures directly into the persisted settings.
    /// </summary>
    public partial class HotkeySettingsSection : UserControl, IDisposable
    {
        public static readonly DependencyProperty ViewAchievementsHotkeyButtonTextProperty =
            DependencyProperty.Register(
                nameof(ViewAchievementsHotkeyButtonText),
                typeof(string),
                typeof(HotkeySettingsSection),
                new PropertyMetadata(string.Empty));

        public string ViewAchievementsHotkeyButtonText
        {
            get => (string)GetValue(ViewAchievementsHotkeyButtonTextProperty);
            set => SetValue(ViewAchievementsHotkeyButtonTextProperty, value);
        }

        public static readonly DependencyProperty ManageAchievementsHotkeyButtonTextProperty =
            DependencyProperty.Register(
                nameof(ManageAchievementsHotkeyButtonText),
                typeof(string),
                typeof(HotkeySettingsSection),
                new PropertyMetadata(string.Empty));

        public string ManageAchievementsHotkeyButtonText
        {
            get => (string)GetValue(ManageAchievementsHotkeyButtonTextProperty);
            set => SetValue(ManageAchievementsHotkeyButtonTextProperty, value);
        }

        public static readonly DependencyProperty OverviewHotkeyButtonTextProperty =
            DependencyProperty.Register(
                nameof(OverviewHotkeyButtonText),
                typeof(string),
                typeof(HotkeySettingsSection),
                new PropertyMetadata(string.Empty));

        public string OverviewHotkeyButtonText
        {
            get => (string)GetValue(OverviewHotkeyButtonTextProperty);
            set => SetValue(OverviewHotkeyButtonTextProperty, value);
        }

        public static readonly DependencyProperty OpenSettingsHotkeyButtonTextProperty =
            DependencyProperty.Register(
                nameof(OpenSettingsHotkeyButtonText),
                typeof(string),
                typeof(HotkeySettingsSection),
                new PropertyMetadata(string.Empty));

        public string OpenSettingsHotkeyButtonText
        {
            get => (string)GetValue(OpenSettingsHotkeyButtonTextProperty);
            set => SetValue(OpenSettingsHotkeyButtonTextProperty, value);
        }

        public static readonly DependencyProperty CategoryModeHotkeyButtonTextProperty =
            DependencyProperty.Register(
                nameof(CategoryModeHotkeyButtonText),
                typeof(string),
                typeof(HotkeySettingsSection),
                new PropertyMetadata(string.Empty));

        public string CategoryModeHotkeyButtonText
        {
            get => (string)GetValue(CategoryModeHotkeyButtonTextProperty);
            set => SetValue(CategoryModeHotkeyButtonTextProperty, value);
        }

        public static readonly DependencyProperty TestUnlockHotkeyButtonTextProperty =
            DependencyProperty.Register(
                nameof(TestUnlockHotkeyButtonText),
                typeof(string),
                typeof(HotkeySettingsSection),
                new PropertyMetadata(string.Empty));

        public string TestUnlockHotkeyButtonText
        {
            get => (string)GetValue(TestUnlockHotkeyButtonTextProperty);
            set => SetValue(TestUnlockHotkeyButtonTextProperty, value);
        }

        public static readonly DependencyProperty WorkshopHotkeyButtonTextProperty =
            DependencyProperty.Register(
                nameof(WorkshopHotkeyButtonText),
                typeof(string),
                typeof(HotkeySettingsSection),
                new PropertyMetadata(string.Empty));

        public string WorkshopHotkeyButtonText
        {
            get => (string)GetValue(WorkshopHotkeyButtonTextProperty);
            set => SetValue(WorkshopHotkeyButtonTextProperty, value);
        }

        public static readonly DependencyProperty AchievementEditorHotkeyButtonTextProperty =
            DependencyProperty.Register(
                nameof(AchievementEditorHotkeyButtonText),
                typeof(string),
                typeof(HotkeySettingsSection),
                new PropertyMetadata(string.Empty));

        public string AchievementEditorHotkeyButtonText
        {
            get => (string)GetValue(AchievementEditorHotkeyButtonTextProperty);
            set => SetValue(AchievementEditorHotkeyButtonTextProperty, value);
        }

        public static readonly DependencyProperty HotkeyCaptureStatusTextProperty =
            DependencyProperty.Register(
                nameof(HotkeyCaptureStatusText),
                typeof(string),
                typeof(HotkeySettingsSection),
                new PropertyMetadata(string.Empty));

        public string HotkeyCaptureStatusText
        {
            get => (string)GetValue(HotkeyCaptureStatusTextProperty);
            set => SetValue(HotkeyCaptureStatusTextProperty, value);
        }

        private enum HotkeyCaptureTarget
        {
            ViewAchievements,
            ManageAchievements,
            Overview,
            OpenSettings,
            CategoryMode,
            TestUnlock,
            Workshop,
            AchievementEditor
        }

        private static readonly HotkeyCaptureTarget[] AllTargets =
            (HotkeyCaptureTarget[])Enum.GetValues(typeof(HotkeyCaptureTarget));

        private readonly PlayniteAchievementsSettings _settings;
        private readonly PersistedSettingsSubscription _persistedSubscription;
        private HotkeyCaptureTarget? _capturingHotkey;
        private static readonly TimeSpan ControllerCaptureTimeout = TimeSpan.FromSeconds(10);

        private HotkeyCaptureTarget? _capturingController;
        private ControllerChordCapture _controllerCapture;
        private IDisposable _controllerCaptureLease;
        private DispatcherTimer _controllerCaptureTimer;

        public HotkeySettingsSection()
        {
            InitializeComponent();
        }

        internal HotkeySettingsSection(PlayniteAchievementsSettings settings)
            : this()
        {
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));

            _persistedSubscription = new PersistedSettingsSubscription(
                _settings,
                OnPersistedPropertyChanged,
                UpdateHotkeyButtonTexts);

            UpdateHotkeyButtonTexts();
            Unloaded += (_, __) => EndControllerCapture();
        }

        private void OnPersistedPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(PersistedSettings.ViewAchievementsControllerHotkey) ||
                e.PropertyName == nameof(PersistedSettings.ManageAchievementsControllerHotkey) ||
                e.PropertyName == nameof(PersistedSettings.OverviewControllerHotkey) ||
                e.PropertyName == nameof(PersistedSettings.OpenSettingsControllerHotkey) ||
                e.PropertyName == nameof(PersistedSettings.CategoryModeControllerHotkey) ||
                e.PropertyName == nameof(PersistedSettings.TestUnlockControllerHotkey) ||
                e.PropertyName == nameof(PersistedSettings.WorkshopControllerHotkey) ||
                e.PropertyName == nameof(PersistedSettings.AchievementEditorControllerHotkey))
            {
                UpdateHotkeyButtonTexts();
                return;
            }

            if (e.PropertyName == nameof(PersistedSettings.ViewAchievementsHotkey) ||
                e.PropertyName == nameof(PersistedSettings.ManageAchievementsHotkey) ||
                e.PropertyName == nameof(PersistedSettings.OverviewHotkey) ||
                e.PropertyName == nameof(PersistedSettings.OpenSettingsHotkey) ||
                e.PropertyName == nameof(PersistedSettings.CategoryModeHotkey) ||
                e.PropertyName == nameof(PersistedSettings.TestUnlockHotkey) ||
                e.PropertyName == nameof(PersistedSettings.WorkshopHotkey) ||
                e.PropertyName == nameof(PersistedSettings.AchievementEditorHotkey))
            {
                UpdateHotkeyButtonTexts();
            }
        }

        private void HotkeyCapture_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button button &&
                button.CommandParameter is string targetName &&
                Enum.TryParse(targetName, out HotkeyCaptureTarget target))
            {
                StartHotkeyCapture(target, button);
            }
        }

        private void ResetHotkey_Click(object sender, RoutedEventArgs e)
        {
            var persisted = _settings?.Persisted;
            if (persisted == null)
            {
                return;
            }

            if (!(sender is Button { CommandParameter: string targetName }) ||
                !Enum.TryParse(targetName, out HotkeyCaptureTarget target))
            {
                return;
            }

            SetPersistedHotkey(target, GetDefaultHotkey(target));
            SetPersistedControllerHotkey(target, GetDefaultControllerHotkey(target));
            EndControllerCapture();
            EndHotkeyCapture();
        }

        private void HotkeyCapture_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (!_capturingHotkey.HasValue)
            {
                return;
            }

            var target = _capturingHotkey.Value;
            if (!ReferenceEquals(sender, GetCaptureButton(target)))
            {
                return;
            }

            e.Handled = true;
            var key = GetEffectiveHotkeyCaptureKey(e);
            if (key == Key.Escape)
            {
                EndHotkeyCapture();
                return;
            }

            if (key == Key.Back || key == Key.Delete)
            {
                SetPersistedHotkey(target, string.Empty);
                EndHotkeyCapture();
                return;
            }

            if (!AchievementHotkeyGesture.TryCreate(key, Keyboard.Modifiers, out var gesture))
            {
                HotkeyCaptureStatusText = L("LOCPlayAch_Hotkeys_InvalidShortcut");
                return;
            }

            if (IsDuplicateHotkey(target, gesture))
            {
                HotkeyCaptureStatusText = L("LOCPlayAch_Hotkeys_DuplicateShortcut");
                return;
            }

            SetPersistedHotkey(target, gesture.ToString());
            EndHotkeyCapture();
        }

        private void StartHotkeyCapture(HotkeyCaptureTarget target, Button button)
        {
            EndControllerCapture();

            // Refresh every button from persisted state first, then mark only the captured one.
            _capturingHotkey = null;
            UpdateHotkeyButtonTexts();

            _capturingHotkey = target;
            HotkeyCaptureStatusText = L("LOCPlayAch_Hotkeys_CapturePrompt");
            SetHotkeyButtonText(target, L("LOCPlayAch_Hotkeys_CapturePrompt"));

            button?.Focus();
            Keyboard.Focus(button);
        }

        private void EndHotkeyCapture()
        {
            _capturingHotkey = null;
            HotkeyCaptureStatusText = string.Empty;
            UpdateHotkeyButtonTexts();
        }

        private string GetPersistedHotkey(HotkeyCaptureTarget target)
        {
            var persisted = _settings?.Persisted;
            switch (target)
            {
                case HotkeyCaptureTarget.ViewAchievements: return persisted?.ViewAchievementsHotkey;
                case HotkeyCaptureTarget.ManageAchievements: return persisted?.ManageAchievementsHotkey;
                case HotkeyCaptureTarget.Overview: return persisted?.OverviewHotkey;
                case HotkeyCaptureTarget.OpenSettings: return persisted?.OpenSettingsHotkey;
                case HotkeyCaptureTarget.CategoryMode: return persisted?.CategoryModeHotkey;
                case HotkeyCaptureTarget.TestUnlock: return persisted?.TestUnlockHotkey;
                case HotkeyCaptureTarget.Workshop: return persisted?.WorkshopHotkey;
                case HotkeyCaptureTarget.AchievementEditor: return persisted?.AchievementEditorHotkey;
                default: return null;
            }
        }

        private void SetPersistedHotkey(HotkeyCaptureTarget target, string hotkey)
        {
            var persisted = _settings?.Persisted;
            if (persisted == null)
            {
                return;
            }

            switch (target)
            {
                case HotkeyCaptureTarget.ViewAchievements: persisted.ViewAchievementsHotkey = hotkey; break;
                case HotkeyCaptureTarget.ManageAchievements: persisted.ManageAchievementsHotkey = hotkey; break;
                case HotkeyCaptureTarget.Overview: persisted.OverviewHotkey = hotkey; break;
                case HotkeyCaptureTarget.OpenSettings: persisted.OpenSettingsHotkey = hotkey; break;
                case HotkeyCaptureTarget.CategoryMode: persisted.CategoryModeHotkey = hotkey; break;
                case HotkeyCaptureTarget.TestUnlock: persisted.TestUnlockHotkey = hotkey; break;
                case HotkeyCaptureTarget.Workshop: persisted.WorkshopHotkey = hotkey; break;
                case HotkeyCaptureTarget.AchievementEditor: persisted.AchievementEditorHotkey = hotkey; break;
            }
        }

        private static string GetDefaultHotkey(HotkeyCaptureTarget target)
        {
            switch (target)
            {
                case HotkeyCaptureTarget.ViewAchievements: return PersistedSettings.DefaultViewAchievementsHotkey;
                case HotkeyCaptureTarget.ManageAchievements: return PersistedSettings.DefaultManageAchievementsHotkey;
                case HotkeyCaptureTarget.Overview: return PersistedSettings.DefaultOverviewHotkey;
                case HotkeyCaptureTarget.OpenSettings: return PersistedSettings.DefaultOpenSettingsHotkey;
                case HotkeyCaptureTarget.CategoryMode: return PersistedSettings.DefaultCategoryModeHotkey;
                case HotkeyCaptureTarget.TestUnlock: return PersistedSettings.DefaultTestUnlockHotkey;
                case HotkeyCaptureTarget.Workshop: return PersistedSettings.DefaultWorkshopHotkey;
                case HotkeyCaptureTarget.AchievementEditor: return PersistedSettings.DefaultAchievementEditorHotkey;
                default: return string.Empty;
            }
        }

        private Button GetCaptureButton(HotkeyCaptureTarget target)
        {
            switch (target)
            {
                case HotkeyCaptureTarget.ViewAchievements: return ViewAchievementsHotkeyCaptureButton;
                case HotkeyCaptureTarget.ManageAchievements: return ManageAchievementsHotkeyCaptureButton;
                case HotkeyCaptureTarget.Overview: return OverviewHotkeyCaptureButton;
                case HotkeyCaptureTarget.OpenSettings: return OpenSettingsHotkeyCaptureButton;
                case HotkeyCaptureTarget.CategoryMode: return CategoryModeHotkeyCaptureButton;
                case HotkeyCaptureTarget.TestUnlock: return TestUnlockHotkeyCaptureButton;
                case HotkeyCaptureTarget.Workshop: return WorkshopHotkeyCaptureButton;
                case HotkeyCaptureTarget.AchievementEditor: return AchievementEditorHotkeyCaptureButton;
                default: return null;
            }
        }

        private void SetHotkeyButtonText(HotkeyCaptureTarget target, string text)
        {
            switch (target)
            {
                case HotkeyCaptureTarget.ViewAchievements: ViewAchievementsHotkeyButtonText = text; break;
                case HotkeyCaptureTarget.ManageAchievements: ManageAchievementsHotkeyButtonText = text; break;
                case HotkeyCaptureTarget.Overview: OverviewHotkeyButtonText = text; break;
                case HotkeyCaptureTarget.OpenSettings: OpenSettingsHotkeyButtonText = text; break;
                case HotkeyCaptureTarget.CategoryMode: CategoryModeHotkeyButtonText = text; break;
                case HotkeyCaptureTarget.TestUnlock: TestUnlockHotkeyButtonText = text; break;
                case HotkeyCaptureTarget.Workshop: WorkshopHotkeyButtonText = text; break;
                case HotkeyCaptureTarget.AchievementEditor: AchievementEditorHotkeyButtonText = text; break;
            }
        }

        private bool IsDuplicateHotkey(HotkeyCaptureTarget target, AchievementHotkeyGesture gesture)
        {
            if (gesture == null || gesture.IsEmpty || _settings?.Persisted == null)
            {
                return false;
            }

            foreach (var other in AllTargets)
            {
                if (other == target)
                {
                    continue;
                }

                if (AchievementHotkeyGesture.TryParse(GetPersistedHotkey(other), out var otherGesture) &&
                    otherGesture != null &&
                    !otherGesture.IsEmpty &&
                    gesture.Equals(otherGesture))
                {
                    return true;
                }
            }

            return false;
        }

        private void UpdateHotkeyButtonTexts()
        {
            if (_capturingHotkey.HasValue)
            {
                return;
            }

            foreach (var target in AllTargets)
            {
                SetHotkeyButtonText(target, FormatHotkeyButtonText(GetPersistedHotkey(target)));
                if (target != _capturingController)
                {
                    SetControllerButtonText(target, FormatControllerButtonText(GetPersistedControllerHotkey(target)));
                }
            }
        }

        private string FormatHotkeyButtonText(string hotkey)
        {
            return string.IsNullOrWhiteSpace(hotkey)
                ? L("LOCPlayAch_Common_None")
                : hotkey;
        }

        private static Key GetEffectiveHotkeyCaptureKey(KeyEventArgs e)
        {
            if (e == null)
            {
                return Key.None;
            }

            if (e.Key == Key.System)
            {
                return e.SystemKey;
            }

            if (e.Key == Key.ImeProcessed)
            {
                return e.ImeProcessedKey;
            }

            return e.Key;
        }

        private void ControllerCapture_Click(object sender, RoutedEventArgs e)
        {
            if (!(sender is Button { CommandParameter: string targetName } button) ||
                !Enum.TryParse(targetName, out HotkeyCaptureTarget target))
            {
                return;
            }

            if (_capturingController == target)
            {
                EndControllerCapture();
                return;
            }

            StartControllerCapture(target, button);
        }

        private void ControllerCapture_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (!_capturingController.HasValue ||
                !ReferenceEquals(sender, GetControllerCaptureButton(_capturingController.Value)))
            {
                return;
            }

            var key = GetEffectiveHotkeyCaptureKey(e);
            if (key == Key.Escape)
            {
                e.Handled = true;
                EndControllerCapture();
            }
            else if (key == Key.Back || key == Key.Delete)
            {
                e.Handled = true;
                var target = _capturingController.Value;
                EndControllerCapture();
                SetPersistedControllerHotkey(target, string.Empty);
            }
        }

        private void StartControllerCapture(HotkeyCaptureTarget target, Button button)
        {
            EndHotkeyCapture();
            EndControllerCapture();

            _capturingController = target;
            _controllerCapture = new ControllerChordCapture();
            var prompt = L("LOCPlayAch_Hotkeys_ControllerCapturePrompt");
            HotkeyCaptureStatusText = prompt;
            SetControllerButtonText(target, prompt);

            _controllerCaptureTimer = new DispatcherTimer(DispatcherPriority.Normal, Dispatcher)
            {
                Interval = ControllerCaptureTimeout
            };
            _controllerCaptureTimer.Tick += (_, __) => EndControllerCapture();
            _controllerCaptureTimer.Start();

            _controllerCaptureLease = ControllerInputPoller.Shared.Subscribe(change =>
                Dispatcher.BeginInvoke(new Action(() => OnControllerCaptureChange(change))));

            button?.Focus();
            Keyboard.Focus(button);
        }

        private void OnControllerCaptureChange(ControllerStateChange change)
        {
            if (!_capturingController.HasValue || _controllerCapture == null)
            {
                return;
            }

            var target = _capturingController.Value;
            var captured = _controllerCapture.Observe(change);
            if (captured == null)
            {
                if (!_controllerCapture.Pending.IsEmpty)
                {
                    SetControllerButtonText(target, FormatControllerGesture(_controllerCapture.Pending));
                }

                return;
            }

            if (IsDuplicateControllerHotkey(target, captured))
            {
                HotkeyCaptureStatusText = L("LOCPlayAch_Hotkeys_DuplicateShortcut");
                SetControllerButtonText(target, L("LOCPlayAch_Hotkeys_ControllerCapturePrompt"));
                _controllerCaptureTimer?.Stop();
                _controllerCaptureTimer?.Start();
                return;
            }

            EndControllerCapture();
            SetPersistedControllerHotkey(target, captured.ToString());
            if (captured.ButtonCount == 1)
            {
                HotkeyCaptureStatusText = L("LOCPlayAch_Hotkeys_SingleButtonNote");
            }
        }

        private void EndControllerCapture()
        {
            _controllerCaptureLease?.Dispose();
            _controllerCaptureLease = null;
            _controllerCaptureTimer?.Stop();
            _controllerCaptureTimer = null;
            _controllerCapture = null;

            if (!_capturingController.HasValue)
            {
                return;
            }

            _capturingController = null;
            HotkeyCaptureStatusText = string.Empty;
            UpdateHotkeyButtonTexts();
        }

        private bool IsDuplicateControllerHotkey(HotkeyCaptureTarget target, ControllerHotkeyGesture gesture)
        {
            foreach (var other in AllTargets)
            {
                if (other != target &&
                    ControllerHotkeyGesture.TryParse(GetPersistedControllerHotkey(other), out var otherGesture) &&
                    otherGesture != null &&
                    !otherGesture.IsEmpty &&
                    gesture.Equals(otherGesture))
                {
                    return true;
                }
            }

            return false;
        }

        private string FormatControllerButtonText(string hotkey)
        {
            return ControllerHotkeyGesture.TryParse(hotkey, out var gesture) && gesture != null && !gesture.IsEmpty
                ? FormatControllerGesture(gesture)
                : L("LOCPlayAch_Common_None");
        }

        private static string FormatControllerGesture(ControllerHotkeyGesture gesture)
        {
            return gesture.ToDisplayString(L("LOCPlayAch_Hotkeys_ControllerButtonFormat"));
        }

        private string GetPersistedControllerHotkey(HotkeyCaptureTarget target)
        {
            var persisted = _settings?.Persisted;
            switch (target)
            {
                case HotkeyCaptureTarget.ViewAchievements: return persisted?.ViewAchievementsControllerHotkey;
                case HotkeyCaptureTarget.ManageAchievements: return persisted?.ManageAchievementsControllerHotkey;
                case HotkeyCaptureTarget.Overview: return persisted?.OverviewControllerHotkey;
                case HotkeyCaptureTarget.OpenSettings: return persisted?.OpenSettingsControllerHotkey;
                case HotkeyCaptureTarget.CategoryMode: return persisted?.CategoryModeControllerHotkey;
                case HotkeyCaptureTarget.TestUnlock: return persisted?.TestUnlockControllerHotkey;
                case HotkeyCaptureTarget.Workshop: return persisted?.WorkshopControllerHotkey;
                case HotkeyCaptureTarget.AchievementEditor: return persisted?.AchievementEditorControllerHotkey;
                default: return null;
            }
        }

        private void SetPersistedControllerHotkey(HotkeyCaptureTarget target, string hotkey)
        {
            var persisted = _settings?.Persisted;
            if (persisted == null)
            {
                return;
            }

            switch (target)
            {
                case HotkeyCaptureTarget.ViewAchievements: persisted.ViewAchievementsControllerHotkey = hotkey; break;
                case HotkeyCaptureTarget.ManageAchievements: persisted.ManageAchievementsControllerHotkey = hotkey; break;
                case HotkeyCaptureTarget.Overview: persisted.OverviewControllerHotkey = hotkey; break;
                case HotkeyCaptureTarget.OpenSettings: persisted.OpenSettingsControllerHotkey = hotkey; break;
                case HotkeyCaptureTarget.CategoryMode: persisted.CategoryModeControllerHotkey = hotkey; break;
                case HotkeyCaptureTarget.TestUnlock: persisted.TestUnlockControllerHotkey = hotkey; break;
                case HotkeyCaptureTarget.Workshop: persisted.WorkshopControllerHotkey = hotkey; break;
                case HotkeyCaptureTarget.AchievementEditor: persisted.AchievementEditorControllerHotkey = hotkey; break;
            }
        }

        private static string GetDefaultControllerHotkey(HotkeyCaptureTarget target)
        {
            switch (target)
            {
                case HotkeyCaptureTarget.ViewAchievements: return PersistedSettings.DefaultViewAchievementsControllerHotkey;
                case HotkeyCaptureTarget.ManageAchievements: return PersistedSettings.DefaultManageAchievementsControllerHotkey;
                case HotkeyCaptureTarget.Overview: return PersistedSettings.DefaultOverviewControllerHotkey;
                case HotkeyCaptureTarget.OpenSettings: return PersistedSettings.DefaultOpenSettingsControllerHotkey;
                case HotkeyCaptureTarget.CategoryMode: return PersistedSettings.DefaultCategoryModeControllerHotkey;
                case HotkeyCaptureTarget.TestUnlock: return PersistedSettings.DefaultTestUnlockControllerHotkey;
                case HotkeyCaptureTarget.Workshop: return PersistedSettings.DefaultWorkshopControllerHotkey;
                case HotkeyCaptureTarget.AchievementEditor: return PersistedSettings.DefaultAchievementEditorControllerHotkey;
                default: return string.Empty;
            }
        }

        private Button GetControllerCaptureButton(HotkeyCaptureTarget target)
        {
            switch (target)
            {
                case HotkeyCaptureTarget.ViewAchievements: return ViewAchievementsControllerCaptureButton;
                case HotkeyCaptureTarget.ManageAchievements: return ManageAchievementsControllerCaptureButton;
                case HotkeyCaptureTarget.Overview: return OverviewControllerCaptureButton;
                case HotkeyCaptureTarget.OpenSettings: return OpenSettingsControllerCaptureButton;
                case HotkeyCaptureTarget.CategoryMode: return CategoryModeControllerCaptureButton;
                case HotkeyCaptureTarget.TestUnlock: return TestUnlockControllerCaptureButton;
                case HotkeyCaptureTarget.Workshop: return WorkshopControllerCaptureButton;
                case HotkeyCaptureTarget.AchievementEditor: return AchievementEditorControllerCaptureButton;
                default: return null;
            }
        }

        private void SetControllerButtonText(HotkeyCaptureTarget target, string text)
        {
            var button = GetControllerCaptureButton(target);
            if (button != null)
            {
                button.Content = text;
            }
        }

        public void Dispose()
        {
            EndControllerCapture();
            _persistedSubscription?.Dispose();
        }

        private static string L(string key)
        {
            return ResourceProvider.GetString(key);
        }
    }
}
