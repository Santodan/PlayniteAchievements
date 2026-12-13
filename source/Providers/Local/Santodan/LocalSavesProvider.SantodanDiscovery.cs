using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Playnite.SDK.Models;
using PlayniteAchievements.Services.InGameMonitoring;

namespace PlayniteAchievements.Providers.Local
{
    public partial class LocalSavesProvider
    {
        private sealed class SantodanFolderResolution
        {
            public bool Resolved;
            public string Folder;
            public IReadOnlyList<string> Candidates;
            public bool Overridden;
            public bool Ambiguous;
        }

        // Minimal shared resolver hook; disabled/manual/upstream calls use the original body.
        private bool TryResolveLocalFolder(Game game, string appId, out string folderPath,
            out IReadOnlyList<string> candidateFolders, out bool isOverridden, out bool isAmbiguous)
        {
            if (!SantodanPollingScope.IsActive || game == null ||
                ProviderRegistry.Settings<LocalSettings>()?.ReuseCustomPollingDiscoveryWithinPoll != true)
                return TryResolveLocalFolderUncached(game, appId, out folderPath, out candidateFolders,
                    out isOverridden, out isAmbiguous);

            var key = JsonConvert.SerializeObject(new { game.Id, appId, Configuration = GetSantodanPollingConfiguration(game) });
            var result = SantodanPollingScope.GetOrDiscover(this, key, () =>
            {
                var value = new SantodanFolderResolution();
                value.Resolved = TryResolveLocalFolderUncached(game, appId, out value.Folder,
                    out value.Candidates, out value.Overridden, out value.Ambiguous);
                // Callers must not mutate the stored candidate list.
                value.Candidates = value.Candidates?.ToArray();
                return value;
            });
            folderPath = result.Folder;
            candidateFolders = result.Candidates?.ToArray();
            isOverridden = result.Overridden;
            isAmbiguous = result.Ambiguous;
            return result.Resolved;
        }

        // Every save file Local can read in a folder (or beside a file), for the per-game picker:
        // a folder holding several (OnlineFix's empty Achievements.ini and its Stats.ini, #97)
        // lets the user point the override at the one file that should be read.
        internal IReadOnlyList<string> GetLocalSaveFileChoices(string folderOrFilePath)
        {
            string folder;
            try
            {
                folder = System.IO.File.Exists(folderOrFilePath) ? System.IO.Path.GetDirectoryName(folderOrFilePath) : folderOrFilePath;
                if (string.IsNullOrWhiteSpace(folder) || !System.IO.Directory.Exists(folder))
                {
                    return System.Array.Empty<string>();
                }
            }
            catch (System.Exception ex) when (ex is System.ArgumentException || ex is System.NotSupportedException || ex is System.IO.PathTooLongException)
            {
                return System.Array.Empty<string>();
            }

            var files = new List<string>();
            AddExistingPath(files, ResolveAchievementFilePath(folder, "achievements.json"));
            foreach (var iniFileName in LocalAchievementIniFileNames)
            {
                AddExistingPath(files, ResolveAchievementFilePath(folder, iniFileName));
            }

            foreach (var statsPath in FindAwnStatsFiles(files, folder))
            {
                AddExistingPath(files, statsPath);
            }

            return files
                .Select(GetExistingPathDisplayCasing)
                .Distinct(System.StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        // OpenFileDialog filter listing every save file name Local recognizes.
        internal static string LocalSaveFileDialogFilter
        {
            get
            {
                var names = new[] { "achievements.json" }
                    .Concat(LocalAchievementIniFileNames)
                    .Concat(new[] { "Stats.ini" })
                    .Distinct(System.StringComparer.OrdinalIgnoreCase)
                    .ToList();
                var pattern = string.Join(";", names);
                return "Achievement save files (" + pattern + ")|" + pattern +
                    "|JSON files (*.json)|*.json|INI files (*.ini)|*.ini|All files (*.*)|*.*";
            }
        }
    }
}
