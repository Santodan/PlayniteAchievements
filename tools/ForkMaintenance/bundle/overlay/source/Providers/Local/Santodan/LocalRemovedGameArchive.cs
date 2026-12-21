using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace PlayniteAchievements.Providers.Local
{
    internal sealed class LocalRemovedGame
    {
        public Guid GameId { get; set; }
        public string Name { get; set; }
        public string InstallDirectory { get; set; }
        public List<string> Platforms { get; set; } = new List<string>();
        public DateTime RemovedUtc { get; set; }
        // Per-game LocalSettings values, keyed by the settings property that held them.
        public Dictionary<string, JToken> Overrides { get; set; } = new Dictionary<string, JToken>();
        public Dictionary<string, DateTime?> Unlocks { get; set; } = new Dictionary<string, DateTime?>();
        // The re-added game still waiting for its unlocks.
        public Guid RestoredTo { get; set; }
    }

    /// <summary>
    /// Keeps a removed game's Local overrides and unlocks, so that the same game added again
    /// (which gets a new Playnite ID) receives them back.
    /// </summary>
    internal sealed class LocalRemovedGameArchive
    {
        internal const int MaxEntries = 200;
        private static readonly object FileLock = new object();
        private readonly string _path;

        internal LocalRemovedGameArchive(string userDataPath)
        {
            _path = Path.Combine(userDataPath, "local_removed_games.json");
        }

        /// <summary>Moves the game's per-game values out of <paramref name="settings"/>.</summary>
        internal static Dictionary<string, JToken> TakeOverrides(object settings, Guid gameId)
        {
            var taken = new Dictionary<string, JToken>();
            foreach (var pair in PerGameMaps(settings))
            {
                if (!pair.Value.Contains(gameId)) continue;
                var value = pair.Value[gameId];
                taken[pair.Key] = value == null ? JValue.CreateNull() : JToken.FromObject(value);
                pair.Value.Remove(gameId);
            }
            return taken;
        }

        /// <summary>Puts archived values back under the new ID without replacing anything set since.</summary>
        internal static bool RestoreOverrides(object settings, Guid gameId, IDictionary<string, JToken> overrides)
        {
            var restored = false;
            var maps = PerGameMaps(settings).ToDictionary(pair => pair.Key, pair => pair.Value);
            foreach (var pair in overrides ?? new Dictionary<string, JToken>())
            {
                if (!maps.TryGetValue(pair.Key, out var map) || map.Contains(gameId)) continue;
                map[gameId] = pair.Value.ToObject(map.GetType().GetGenericArguments()[1]);
                restored = true;
            }
            return restored;
        }

        internal static IEnumerable<Guid> OverriddenGameIds(object settings) =>
            PerGameMaps(settings).SelectMany(pair => pair.Value.Keys.Cast<Guid>()).Distinct().ToList();

        private static IEnumerable<KeyValuePair<string, IDictionary>> PerGameMaps(object settings) =>
            settings.GetType().GetProperties()
                .Where(p => p.PropertyType.IsGenericType && p.PropertyType.GetGenericTypeDefinition() == typeof(Dictionary<,>) &&
                    p.PropertyType.GetGenericArguments()[0] == typeof(Guid))
                .Select(p => new KeyValuePair<string, IDictionary>(p.Name, p.GetValue(settings) as IDictionary))
                .Where(pair => pair.Value != null);

        internal void Add(LocalRemovedGame entry)
        {
            if (entry == null || (entry.Overrides.Count == 0 && entry.Unlocks.Count == 0)) return;
            lock (FileLock)
            {
                var entries = Load();
                entries.RemoveAll(e => e.GameId == entry.GameId || e.RestoredTo == entry.GameId);
                entries.Add(entry);
                Save(entries.Skip(Math.Max(0, entries.Count - MaxEntries)).ToList());
            }
        }

        /// <summary>
        /// The entry belonging to a game now in the library: the one already claimed by it, the one
        /// under its own ID, or the newest unclaimed one of the same name and platform or folder.
        /// Claiming it marks it for this game.
        /// </summary>
        internal LocalRemovedGame Claim(Guid gameId, string name, string installDirectory, IEnumerable<string> platforms)
        {
            lock (FileLock)
            {
                if (!File.Exists(_path)) return null;
                var entries = Load();
                var entry = entries.LastOrDefault(e => e.RestoredTo == gameId) ??
                    entries.LastOrDefault(e => e.RestoredTo == Guid.Empty && e.GameId == gameId) ??
                    entries.LastOrDefault(e => e.RestoredTo == Guid.Empty && IsSameGame(e, name, installDirectory, platforms));
                if (entry != null && entry.RestoredTo != gameId)
                {
                    entry.RestoredTo = gameId;
                    Save(entries);
                }
                return entry;
            }
        }

        /// <summary>Records what is left to restore; an entry with nothing left is dropped.</summary>
        internal void Complete(LocalRemovedGame done)
        {
            lock (FileLock)
            {
                var entries = Load();
                var index = entries.FindIndex(e => e.GameId == done.GameId && e.RestoredTo == done.RestoredTo);
                if (index < 0) return;
                if (done.Overrides.Count == 0 && done.Unlocks.Count == 0) entries.RemoveAt(index);
                else entries[index] = done;
                Save(entries);
            }
        }

        internal static bool IsSameGame(LocalRemovedGame entry, string name, string installDirectory, IEnumerable<string> platforms)
        {
            var title = Title(name);
            if (title.Length == 0 || title != Title(entry.Name)) return false;
            var folder = Folder(installDirectory);
            if (folder.Length > 0 && folder == Folder(entry.InstallDirectory)) return true;
            var mine = (platforms ?? Enumerable.Empty<string>()).Where(p => !string.IsNullOrWhiteSpace(p)).ToList();
            return mine.Count == 0 || entry.Platforms.Count == 0 || mine.Intersect(entry.Platforms, StringComparer.OrdinalIgnoreCase).Any();
        }

        // "Sonic the Hedgehog (2006)" and "Sonic the Hedgehog" are one title.
        private static string Title(string name) =>
            Regex.Replace(Regex.Replace(name ?? "", @"\([^)]*\)|\[[^\]]*\]", ""), @"[^\p{L}\p{Nd}]", "").ToLowerInvariant();

        private static string Folder(string path) => (path ?? "").Trim().TrimEnd('\\', '/').ToLowerInvariant();

        private List<LocalRemovedGame> Load()
        {
            try
            {
                return File.Exists(_path)
                    ? JsonConvert.DeserializeObject<List<LocalRemovedGame>>(File.ReadAllText(_path)) ?? new List<LocalRemovedGame>()
                    : new List<LocalRemovedGame>();
            }
            catch (JsonException) { return new List<LocalRemovedGame>(); }
        }

        private void Save(List<LocalRemovedGame> entries)
        {
            var temporary = _path + ".tmp";
            File.WriteAllText(temporary, JsonConvert.SerializeObject(entries));
            if (File.Exists(_path)) File.Replace(temporary, _path, null);
            else File.Move(temporary, _path);
        }
    }
}
