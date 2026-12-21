using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using PlayniteAchievements.Models.Achievements;

namespace PlayniteAchievements.Services.Images
{
    /// <summary>
    /// GameJolt serves a placeholder image for a hidden trophy until it is unlocked, and icons are
    /// cached per achievement, so the cached file has to be dropped when the image address changes.
    /// </summary>
    internal sealed class GameJoltRevealedIcons
    {
        private static readonly object FileLock = new object();
        private readonly string _path;

        internal GameJoltRevealedIcons(string userDataPath)
        {
            _path = Path.Combine(userDataPath, "gamejolt_icon_sources.json");
        }

        /// <summary>
        /// Records each achievement's icon address and returns the ones whose cached file is out of
        /// date. Without a record, only unlocked hidden trophies can hold a placeholder.
        /// </summary>
        internal List<string> Update(Guid gameId, IEnumerable<AchievementDetail> achievements)
        {
            lock (FileLock)
            {
                var all = Load();
                if (!all.TryGetValue(gameId, out var known)) all[gameId] = known = new Dictionary<string, string>();
                var stale = new List<string>();
                var changed = false;
                foreach (var row in achievements)
                {
                    var url = row?.UnlockedIconPath;
                    if (string.IsNullOrWhiteSpace(row?.ApiName) || url == null ||
                        !url.StartsWith("http", StringComparison.OrdinalIgnoreCase)) continue;
                    var recorded = known.TryGetValue(row.ApiName, out var previous);
                    if (recorded ? previous != url : row.Hidden && row.Unlocked) stale.Add(row.ApiName);
                    // A hidden trophy unlocked later must still count as changed, so record every address.
                    if (!recorded || previous != url)
                    {
                        known[row.ApiName] = url;
                        changed = true;
                    }
                }
                if (changed) File.WriteAllText(_path, JsonConvert.SerializeObject(all));
                return stale;
            }
        }

        private Dictionary<Guid, Dictionary<string, string>> Load()
        {
            try
            {
                return File.Exists(_path)
                    ? JsonConvert.DeserializeObject<Dictionary<Guid, Dictionary<string, string>>>(File.ReadAllText(_path))
                        ?? new Dictionary<Guid, Dictionary<string, string>>()
                    : new Dictionary<Guid, Dictionary<string, string>>();
            }
            catch (JsonException) { return new Dictionary<Guid, Dictionary<string, string>>(); }
        }
    }
}
