using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json;

namespace PlayniteAchievements.Providers.Local
{
    /// <summary>
    /// Fallback for ports with their own folder layout (#93, e.g. Forza Horizon PinyonShift keeps
    /// source\0.1.1\.local\preview\user\achievements\4D5309C9.toml): when the standard paths find
    /// no unlock or definition file, the install folder is searched recursively, within bounds.
    /// Found files are kept in native_deep_scan.json so later refreshes skip the walk; a cached
    /// file that no longer exists (port updated or moved) triggers a new search.
    /// </summary>
    internal static class NativeDeepScan
    {
        private const int MaxDepth = 10, MaxDirectories = 6000;
        private static readonly TimeSpan MaxDuration = TimeSpan.FromSeconds(4), MissRetry = TimeSpan.FromMinutes(10);
        // Kyty saves live in the emulator, XLLN state in its own folders and the two EA patches in
        // AppData/Documents; their generic names (settings.txt) would only find unrelated files.
        // Meritline, RecompLauncher and the collection launchers keep their files in fixed places of their own.
        private static readonly HashSet<string> Unsupported = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "kytyps5", "xlln", "markerpatch", "madnesspatch", "meritline", "recomplauncher", "evac", "cogbox" };

        internal static bool Supports(string source) => !string.IsNullOrWhiteSpace(source) && !Unsupported.Contains(source);
        // Sources whose unlock files are distinctive enough to identify an undetected install.
        private static readonly string[] DetectableSources = { "x360recomp", "ps3recomp" };
        private static readonly object Gate = new object();
        private static readonly Dictionary<string, DateTime> Misses = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        private static Dictionary<string, Entry> _cache;
        private static string _cacheFile;

        internal sealed class Entry
        {
            public string Source { get; set; }
            public List<string> Saves { get; set; } = new List<string>();
            public List<string> Schemas { get; set; } = new List<string>();
        }

        /// <summary>Where found paths persist (the plugin data folder); unset keeps them in memory.</summary>
        internal static string CacheFile
        {
            get { lock (Gate) return _cacheFile; }
            set { lock (Gate) { if (!string.Equals(_cacheFile, value, StringComparison.OrdinalIgnoreCase)) { _cacheFile = value; _cache = null; } } }
        }

        /// <summary>Unlock and definition candidates for a source under root, cached or found by a new walk.</summary>
        internal static Entry Find(string root, string source)
        {
            if (string.IsNullOrWhiteSpace(root) || !Supports(source) || !Directory.Exists(root)) return new Entry();
            var key = Key(root, source);
            lock (Gate)
            {
                if (Cache().TryGetValue(key, out var cached) && cached.Saves.Concat(cached.Schemas).Any(File.Exists))
                    return Existing(cached);
                if (Misses.TryGetValue(key, out var missed) && DateTime.UtcNow - missed < MissRetry) return new Entry();
            }
            var found = Scan(root, new[] { source }).FirstOrDefault() ?? new Entry { Source = source };
            Remember(key, found);
            return found;
        }

        /// <summary>A source from an earlier deep search of root whose files still exist; never walks the folder.</summary>
        internal static string CachedSource(string root)
        {
            if (string.IsNullOrWhiteSpace(root)) return null;
            var prefix = Normalize(root) + "|";
            lock (Gate)
            {
                var sources = Cache().Where(p => p.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
                    DetectableSources.Contains(p.Value.Source) && p.Value.Saves.Any(File.Exists)).Select(p => p.Value.Source).Distinct().ToList();
                return sources.Count == 1 ? sources[0] : null;
            }
        }

        /// <summary>Walks root for a recognisable port when automatic detection failed (Inspect only).</summary>
        internal static string Detect(string root)
        {
            if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) return null;
            var cached = CachedSource(root);
            if (cached != null) return cached;
            var hits = Scan(root, DetectableSources).Where(e => e.Saves.Count > 0).ToList();
            if (hits.Count != 1) return null; // Unknown or ambiguous: the user chooses the source.
            Remember(Key(root, hits[0].Source), hits[0]);
            return hits[0].Source;
        }

        private static List<Entry> Scan(string root, IEnumerable<string> sources)
        {
            var targets = sources.Select(s => new
            {
                Entry = new Entry { Source = s },
                Saves = NativeLocationFiles.SavePatterns(s).Select(Wildcard).ToArray(),
                Schemas = NativeLocationFiles.DefinitionPatterns(s).Select(Wildcard).ToArray()
            }).ToList();
            var clock = Stopwatch.StartNew();
            foreach (var file in NativeSourceReader.Files(root, "*", MaxDepth, MaxDirectories))
            {
                if (clock.Elapsed > MaxDuration) break;
                var name = Path.GetFileName(file);
                foreach (var target in targets)
                {
                    if (target.Saves.Any(p => p.IsMatch(name)) && SaveAccepted(target.Entry.Source, file) && target.Entry.Saves.Count < 32) target.Entry.Saves.Add(file);
                    if (target.Schemas.Any(p => p.IsMatch(name)) && target.Entry.Schemas.Count < 32) target.Entry.Schemas.Add(file);
                }
            }
            return targets.Select(t => t.Entry).Where(e => e.Saves.Count > 0 || e.Schemas.Count > 0).ToList();
        }

        // Generic names need the folder a port actually writes them to, so a stray config is not adopted.
        private static bool SaveAccepted(string source, string file)
        {
            if (source != "x360recomp") return true;
            var name = Path.GetFileNameWithoutExtension(file);
            var folders = Path.GetDirectoryName(file).Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            switch (Path.GetExtension(file).ToLowerInvariant())
            {
                case ".toml": return Regex.IsMatch(name, "^[0-9a-fA-F]{8}$") || name.Equals("achievements", StringComparison.OrdinalIgnoreCase);
                case ".tsv": return folders.Any(f => f.Equals("achievements", StringComparison.OrdinalIgnoreCase));
                default: return folders.LastOrDefault()?.Equals("SaveData", StringComparison.OrdinalIgnoreCase) == true;
            }
        }

        private static Regex Wildcard(string pattern) =>
            new Regex("^" + Regex.Escape(pattern).Replace(@"\*", ".*").Replace(@"\?", ".") + "$", RegexOptions.IgnoreCase);

        private static Entry Existing(Entry entry) => new Entry
        {
            Source = entry.Source,
            Saves = entry.Saves.Where(File.Exists).ToList(),
            Schemas = entry.Schemas.Where(File.Exists).ToList()
        };

        private static void Remember(string key, Entry found)
        {
            lock (Gate)
            {
                if (found.Saves.Count == 0 && found.Schemas.Count == 0)
                {
                    Misses[key] = DateTime.UtcNow;
                    if (!Cache().Remove(key)) return;
                }
                else
                {
                    Misses.Remove(key);
                    Cache()[key] = found;
                }
                Save();
            }
        }

        private static string Normalize(string root)
        {
            try { return Path.GetFullPath(root).TrimEnd('\\', '/'); }
            catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException || ex is PathTooLongException) { return root.TrimEnd('\\', '/'); }
        }

        private static string Key(string root, string source) => Normalize(root) + "|" + source;

        // Callers hold Gate.
        private static Dictionary<string, Entry> Cache()
        {
            if (_cache != null) return _cache;
            _cache = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (!string.IsNullOrWhiteSpace(_cacheFile) && File.Exists(_cacheFile))
                {
                    var stored = JsonConvert.DeserializeObject<Dictionary<string, Entry>>(NativeSourceReader.Text(_cacheFile));
                    if (stored != null)
                        foreach (var pair in stored.Where(p => p.Value != null))
                            _cache[pair.Key] = new Entry { Source = pair.Value.Source, Saves = pair.Value.Saves ?? new List<string>(), Schemas = pair.Value.Schemas ?? new List<string>() };
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is JsonException) { }
            return _cache;
        }

        private static void Save()
        {
            if (string.IsNullOrWhiteSpace(_cacheFile)) return;
            var temporary = _cacheFile + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_cacheFile));
                File.WriteAllText(temporary, JsonConvert.SerializeObject(_cache, Formatting.Indented));
                if (File.Exists(_cacheFile)) File.Replace(temporary, _cacheFile, null); else File.Move(temporary, _cacheFile);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
            finally { try { if (File.Exists(temporary)) File.Delete(temporary); } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { } }
        }
    }
}
