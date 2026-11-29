using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using PlayniteAchievements.Common;
using PlayniteAchievements.Models;
using PlayniteAchievements.Models.Settings;
using PlayniteAchievements.Services.GameCustomData;
using PlayniteAchievements.Services.Logging;
using PlayniteAchievements.Services;
using PlayniteAchievements.Services.UI;
using Playnite.SDK;
using ObservableObject = PlayniteAchievements.Common.ObservableObject;

namespace PlayniteAchievements.ViewModels
{
    /// <summary>
    /// ViewModel for plugin settings.
    /// Handles loading settings and providing them to the plugin.
    /// Implements ISettings to integrate with Playnite's settings system and theme PluginSettings markup extension.
    /// </summary>
    public class PlayniteAchievementsSettingsViewModel : ObservableObject, ISettings
    {
        private readonly ILogger _logger = PluginLogger.GetLogger(nameof(PlayniteAchievementsSettingsViewModel));
        private readonly PlayniteAchievementsPlugin _plugin;
        private PlayniteAchievementsSettings settings;

        public GameCustomDataStore GameCustomDataStore { get; }

        /// <summary>
        /// The settings object containing all plugin configuration.
        /// </summary>
        public PlayniteAchievementsSettings Settings
        {
            get => settings;
            set
            {
                settings = value;
                OnPropertyChanged();
            }
        }

        public PlayniteAchievementsSettingsViewModel(PlayniteAchievementsPlugin plugin)
        {
            _plugin = plugin ?? throw new ArgumentNullException(nameof(plugin));
            using (PerfScope.StartStartup(_logger, "SettingsLoad.CustomDataStore", thresholdMs: 20))
            {
                GameCustomDataStore = new GameCustomDataStore(_plugin.GetPluginUserDataPath(), _logger);
            }

            // Load saved settings with migration support
            var savedSettings = LoadSettingsWithMigration();
            if (savedSettings != null)
            {
                Settings = savedSettings;
                // Set the plugin reference for ISettings methods
                Settings._plugin = _plugin;
                // Initialize DontSerialize properties that are not persisted
                using (PerfScope.StartStartup(_logger, "SettingsLoad.InitializeThemeProperties", thresholdMs: 20))
                {
                    Settings.InitializeThemeProperties();
                }
                _logger.Info($"Settings loaded from storage. EnablePeriodicUpdates={Settings.Persisted.EnablePeriodicUpdates}");
            }
            else
            {
                Settings = new PlayniteAchievementsSettings(_plugin);
                _logger.Info($"No saved settings found. Created new settings with defaults. EnablePeriodicUpdates={Settings.Persisted.EnablePeriodicUpdates}");
            }
        }

        /// <summary>
        /// Loads settings from storage, running migration if needed.
        /// </summary>
        private PlayniteAchievementsSettings LoadSettingsWithMigration()
        {
            try
            {
                // Get the settings file path (Playnite uses config.json)
                var pluginUserDataPath = _plugin.GetPluginUserDataPath();
                var settingsFilePath = Path.Combine(pluginUserDataPath, "config.json");

                if (!File.Exists(settingsFilePath))
                {
                    // Try loading directly as fallback
                    return _plugin.LoadPluginSettings<PlayniteAchievementsSettings>();
                }

                // Read raw JSON and run migration
                var rawJson = File.ReadAllText(settingsFilePath);
                var migrateScope = PerfScope.StartStartup(_logger, "SettingsLoad.Migrate", thresholdMs: 20, context: $"bytes={rawJson.Length}");
                var migratedJson = ProviderSettingsMigration.MigrateFromJson(rawJson);
                var overviewMigratedJson = OverviewSettingsMigration.MigrateFromJson(migratedJson);
                var gridOptionsMigratedJson = GridOptionsSettingsMigration.MigrateFromJson(overviewMigratedJson);
                var appearanceMigratedJson = AppearanceSettingsMigration.MigrateFromJson(gridOptionsMigratedJson);
                var unlockSoundMigratedJson = UnlockSoundSettingsMigration.MigrateFromJson(
                    appearanceMigratedJson,
                    UnlockSoundSettingsMigration.GetUniPlaySongConfigPath(_plugin.PlayniteApi?.Paths?.ExtensionsDataPath));
                var notificationStyleMigratedJson = NotificationStyleSettingsMigration.MigrateFromJson(unlockSoundMigratedJson);
                var metadataMigratedJson = MetadataSettingsMigration.MigrateFromJson(notificationStyleMigratedJson);
                var fullyMigratedJson = GameCustomDataStore.MigrateLegacyConfig(metadataMigratedJson);
                migrateScope?.Dispose();

                // If migration changed the JSON, save the migrated version
                if (fullyMigratedJson != rawJson)
                {
                    _logger.Info("Settings migration updated config.json.");

                    try
                    {
                        var backupPath = BackupHelper.CreateBackup(
                            pluginUserDataPath,
                            "config-migration",
                            settingsFilePath);
                        _logger.Info($"Config migration backup created: {backupPath}");
                        File.WriteAllText(settingsFilePath, fullyMigratedJson);
                    }
                    catch (Exception ex)
                    {
                        _logger.Error(
                            ex,
                            "Failed to create config migration backup or persist migrated config. Using migrated settings in memory for this session.");
                    }
                }

                // Deserialize the (potentially migrated) JSON
                using (PerfScope.StartStartup(_logger, "SettingsLoad.Deserialize", thresholdMs: 20))
                {
                    return Playnite.SDK.Data.Serialization.FromJson<PlayniteAchievementsSettings>(fullyMigratedJson);
                }
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Failed to load settings with migration, falling back to direct load.");
                return _plugin.LoadPluginSettings<PlayniteAchievementsSettings>();
            }
        }

        // ============================================================
        // ISettings IMPLEMENTATION
        // These methods delegate to the nested Settings object
        // ============================================================

        /// <summary>
        /// True between <see cref="BeginEdit"/> and <see cref="CancelEdit"/>/<see cref="EndEdit"/>,
        /// i.e. while a settings window holds a pending edit snapshot. Editors that write straight
        /// to the live persisted tree (the per-grid display settings popup) suppress their own save
        /// while this is true, so the settings window's OK/Cancel decides whether their changes are
        /// written.
        /// </summary>
        public bool IsEditSessionActive => _editingClone != null;

        /// <summary>
        /// The persisted settings a Cancel would restore, or null outside an edit session; for
        /// cleanup that must keep what the snapshot still references.
        /// </summary>
        public PersistedSettings EditSnapshotPersisted => _editingClone?.Persisted;

        /// <summary>
        /// Applies <paramref name="update"/> to the live settings and, while a settings window is
        /// open, to its edit snapshot too, for bookkeeping that records work already done outside
        /// the settings (such as text written to the library) and so must survive a Cancel.
        /// </summary>
        public void UpdatePersistedIncludingEditSnapshot(Action<PersistedSettings> update)
        {
            if (update == null)
            {
                return;
            }

            if (Settings?.Persisted != null)
            {
                update(Settings.Persisted);
            }

            if (_editingClone?.Persisted != null)
            {
                update(_editingClone.Persisted);
            }
        }

        /// <summary>
        /// Saves the tagging settings once they are written to the library (Apply and Sync, Remove
        /// All), so a Cancel cannot restore names and ids the library no longer matches. While a
        /// settings window is open they go into its edit snapshot and are written to disk when the
        /// window closes, by Save or Cancel; otherwise they are written now.
        /// </summary>
        public void SaveTaggingSettings()
        {
            var tagging = Settings?.Persisted?.TaggingSettings;
            if (tagging == null)
            {
                return;
            }

            if (_editingClone?.Persisted != null)
            {
                _editingClone.Persisted.TaggingSettings = tagging.Clone();
            }

            SaveSurvivingCancel();
        }

        /// <summary>
        /// Applies <paramref name="update"/> as <see cref="UpdatePersistedIncludingEditSnapshot"/>
        /// does, then saves it: now when no settings window is open, otherwise when the window
        /// closes, by Save or Cancel.
        /// </summary>
        public void UpdatePersistedAndSave(Action<PersistedSettings> update)
        {
            UpdatePersistedIncludingEditSnapshot(update);
            SaveSurvivingCancel();
        }

        private void SaveSurvivingCancel()
        {
            if (_editingClone == null)
            {
                _plugin.PersistSettingsForUi();
            }
            else
            {
                _saveOnCancel = true;
            }
        }

        public void BeginEdit()
        {
            _saveOnCancel = false;

            // Only persisted settings need an edit snapshot; runtime/theme data can be large.
            _editingClone = new PlayniteAchievementsSettings(_plugin);
            _editingClone.CopyPersistedFrom(Settings);
            _plugin.ProviderRegistry?.BeginEditSession();
        }

        public void CancelEdit()
        {
            // Revert to the cloned settings
            if (_editingClone != null)
            {
                var currentProviderSettings = Settings.Persisted?.ProviderSettings != null
                    ? Settings.Persisted.Clone().ProviderSettings
                    : null;

                Settings.CopyPersistedFrom(_editingClone);

                if (currentProviderSettings != null)
                {
                    Settings.Persisted.ProviderSettings = currentProviderSettings;
                }
            }

            _editingClone = null;
            _plugin.ProviderRegistry?.CancelEditSession();
            _plugin.ProviderRegistry?.SyncFromSettings(Settings.Persisted);
            SyncAchievementNotificationDebugLog();

            if (_saveOnCancel)
            {
                _saveOnCancel = false;
                _plugin.SavePluginSettings(Settings);
            }
            GameCustomDataStore?.SyncRuntimeCaches();
            ApplyThemeResources();
        }

        public void EndEdit()
        {
            _editingClone = null;
            _saveOnCancel = false;
            _plugin.ProviderRegistry?.CommitEditSession(false);
            _plugin.PersistSettingsForUiSilently();
            _plugin.ReconfigureUnlockRecordingForSettingsSave();

            // Sync provider registry from the updated settings
            _plugin.ProviderRegistry?.SyncFromSettings(Settings.Persisted);
            SyncAchievementNotificationDebugLog();
            GameCustomDataStore?.SyncRuntimeCaches();
            ApplyThemeResources();

            // Provider settings (colors, names) are baked into the Overview snapshot and change
            // without a persisted-settings property event, so a settings window save re-reads it.
            _plugin.InvalidateStartPageDataForUi("settings window saved");

            // Notify listeners that settings have been saved (e.g., to refresh provider status in landing page)
            PlayniteAchievementsPlugin.NotifySettingsSaved(settingsWindow: true);
        }

        public bool VerifySettings(out List<string> errors)
        {
            errors = new List<string>();

            var persisted = Settings?.Persisted;
            if (persisted != null)
            {
                ValidateAchievementHotkeys(persisted, errors);
            }

            return errors.Count == 0;
        }

        private void SyncAchievementNotificationDebugLog()
        {
            AchievementNotificationDebugLog.Initialize(_plugin.GetPluginUserDataPath());
            var localSettings = Providers.ProviderRegistry.Settings<Providers.Local.LocalSettings>();
            AchievementNotificationDebugLog.SetEnabled(localSettings?.EnableOverlayDebugLogging == true);
            PollingDebugLog.Configure(_plugin.GetPluginUserDataPath(), localSettings?.EnablePollingDebugLogging == true,
                localSettings?.SampleProcessCpuThreads == true);
            AchievementNotificationDebugLog.LogSettingsSnapshot(
                localSettings,
                Settings?.Persisted,
                "settings-synchronized");
        }

        private static void ValidateAchievementHotkeys(PersistedSettings persisted, List<string> errors)
        {
            var viewLabel = L("LOCPlayAch_Menu_ViewAchievements");
            var manageLabel = L("LOCPlayAch_Menu_ManageAchievements");
            var overviewLabel = L("LOCPlayAch_Menu_OpenOverview");
            var openSettingsLabel = L("LOCPlayAch_Landing_OpenSettings");
            var categoryModeLabel = L("LOCPlayAch_CategorySummaries_ToggleToolTip");
            var testUnlockLabel = L("LOCPlayAch_Hotkeys_FireTestNotification");
            var workshopLabel = L("LOCPlayAch_Workshop_Title");
            var editorLabel = L("LOCPlayAch_Menu_AchievementEditor");
            var invalidMessage = L("LOCPlayAch_Hotkeys_InvalidShortcut");
            var duplicateMessage = L("LOCPlayAch_Hotkeys_DuplicateShortcut");

            var viewValid = TryValidateHotkey(viewLabel, persisted.ViewAchievementsHotkey, invalidMessage, errors, out var viewGesture);
            var manageValid = TryValidateHotkey(manageLabel, persisted.ManageAchievementsHotkey, invalidMessage, errors, out var manageGesture);
            var overviewValid = TryValidateHotkey(overviewLabel, persisted.OverviewHotkey, invalidMessage, errors, out var overviewGesture);
            var openSettingsValid = TryValidateHotkey(openSettingsLabel, persisted.OpenSettingsHotkey, invalidMessage, errors, out var openSettingsGesture);
            var categoryModeValid = TryValidateHotkey(categoryModeLabel, persisted.CategoryModeHotkey, invalidMessage, errors, out var categoryModeGesture);
            var testUnlockValid = TryValidateHotkey(testUnlockLabel, persisted.TestUnlockHotkey, invalidMessage, errors, out var testUnlockGesture);
            var workshopValid = TryValidateHotkey(workshopLabel, persisted.WorkshopHotkey, invalidMessage, errors, out var workshopGesture);
            var editorValid = TryValidateHotkey(editorLabel, persisted.AchievementEditorHotkey, invalidMessage, errors, out var editorGesture);

            var assignedGestures = new List<AchievementHotkeyGesture>();
            AddDuplicateHotkeyError(viewValid, viewGesture, assignedGestures, duplicateMessage, errors);
            AddDuplicateHotkeyError(manageValid, manageGesture, assignedGestures, duplicateMessage, errors);
            AddDuplicateHotkeyError(overviewValid, overviewGesture, assignedGestures, duplicateMessage, errors);
            AddDuplicateHotkeyError(openSettingsValid, openSettingsGesture, assignedGestures, duplicateMessage, errors);
            AddDuplicateHotkeyError(categoryModeValid, categoryModeGesture, assignedGestures, duplicateMessage, errors);
            AddDuplicateHotkeyError(testUnlockValid, testUnlockGesture, assignedGestures, duplicateMessage, errors);
            AddDuplicateHotkeyError(workshopValid, workshopGesture, assignedGestures, duplicateMessage, errors);
            AddDuplicateHotkeyError(editorValid, editorGesture, assignedGestures, duplicateMessage, errors);

            // Controller combinations are a separate namespace: a pad chord never collides with a key.
            var assignedControllerGestures = new List<ControllerHotkeyGesture>();
            foreach (var text in new[]
            {
                persisted.ViewAchievementsControllerHotkey,
                persisted.ManageAchievementsControllerHotkey,
                persisted.OverviewControllerHotkey,
                persisted.OpenSettingsControllerHotkey,
                persisted.CategoryModeControllerHotkey,
                persisted.TestUnlockControllerHotkey,
                persisted.WorkshopControllerHotkey,
                persisted.AchievementEditorControllerHotkey,
            })
            {
                if (!ControllerHotkeyGesture.TryParse(text, out var gesture) || gesture == null || gesture.IsEmpty)
                {
                    continue;
                }

                if (assignedControllerGestures.Contains(gesture))
                {
                    if (!errors.Contains(duplicateMessage))
                    {
                        errors.Add(duplicateMessage);
                    }

                    break;
                }

                assignedControllerGestures.Add(gesture);
            }
        }

        private void ApplyThemeResources()
        {
            PlayAchResourceService.ApplyToApplication(
                Settings?.Persisted?.ResourceOverrides,
                Settings?.Persisted);
        }

        private static void AddDuplicateHotkeyError(
            bool isValid,
            AchievementHotkeyGesture gesture,
            List<AchievementHotkeyGesture> assignedGestures,
            string duplicateMessage,
            List<string> errors)
        {
            if (!isValid || gesture == null || gesture.IsEmpty)
            {
                return;
            }

            if (assignedGestures.Any(existing => existing.Equals(gesture)))
            {
                if (!errors.Contains(duplicateMessage))
                {
                    errors.Add(duplicateMessage);
                }

                return;
            }

            assignedGestures.Add(gesture);
        }

        private static bool TryValidateHotkey(
            string label,
            string text,
            string invalidMessage,
            List<string> errors,
            out AchievementHotkeyGesture gesture)
        {
            gesture = AchievementHotkeyGesture.Empty;
            if (string.IsNullOrWhiteSpace(text))
            {
                return true;
            }

            if (AchievementHotkeyGesture.TryParse(text, out gesture) &&
                gesture != null &&
                !gesture.IsEmpty)
            {
                return true;
            }

            errors.Add($"{label}: {invalidMessage}");
            gesture = AchievementHotkeyGesture.Empty;
            return false;
        }

        private static string L(string key)
        {
            return ResourceProvider.GetString(key);
        }

        private PlayniteAchievementsSettings _editingClone;

        // Set when settings already applied to the library were copied into the edit snapshot,
        // so a Cancel still writes them to disk.
        private bool _saveOnCancel;
    }
}
