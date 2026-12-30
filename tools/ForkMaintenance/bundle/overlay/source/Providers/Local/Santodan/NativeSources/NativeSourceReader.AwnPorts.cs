using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace PlayniteAchievements.Providers.Local
{
    // A game of a collection launcher (EVAC, COGBox) or of RecompLauncher: one Playnite game reads one.
    internal sealed class NativeCollectionEntry
    {
        public string Id, Name, Backend, GameDir, UserBase, TitleId;
    }

    // Sources and layouts ported from Achievement Watcher Next 3.13 (app/parser): the ProtoAchievements
    // and Meritline mods, XEXRecomp's achievements.bin, GOW3rehooked and Lantern Engine (PS4 ports),
    // the EVAC and COGBox collection launchers, RecompLauncher's own achievements and the PS3 trophy
    // sets kept beside the unlock JSON. Files are only read, never run or written.
    internal static partial class NativeSourceReader
    {
        private const int MaxStoreBytes = 32 * 1024 * 1024;

        // A file read whole within `max` bytes; a link or a larger file is refused.
        internal static byte[] Bytes(string path, int max)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) throw new IOException("File not found: " + path);
            var info = new FileInfo(path);
            if (info.Length > max || (info.Attributes & FileAttributes.ReparsePoint) != 0) throw new IOException("File is too large or is a link: " + path);
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                var buffer = new byte[(int)Math.Min(max + 1L, info.Length + 1)];
                int count = 0, read;
                while (count < buffer.Length && (read = stream.Read(buffer, count, buffer.Length - count)) > 0) count += read;
                if (count > max) throw new IOException("File grew while being read; retry after the game saves.");
                Array.Resize(ref buffer, count);
                return buffer;
            }
        }

        private static JObject JsonObject(string file, int max)
        {
            try { return File.Exists(file) ? JToken.Parse(Encoding.UTF8.GetString(Bytes(file, max)).TrimStart('﻿')) as JObject : null; }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is Newtonsoft.Json.JsonException || ex is ArgumentException) { return null; }
        }

        private static bool SameName(string a, string b) => !string.IsNullOrWhiteSpace(a) && !string.IsNullOrWhiteSpace(b) &&
            Regex.Replace(a, @"[^\p{L}\p{Nd}]", "").ToLowerInvariant() == Regex.Replace(b, @"[^\p{L}\p{Nd}]", "").ToLowerInvariant();

        // The collection game a Playnite game reads: the one entered in Local Overrides, else the one
        // named like the game, else the only one.
        private static NativeCollectionEntry PickCollectionGame(IList<NativeCollectionEntry> games, string selected, string gameName, string label)
        {
            if (games.Count == 0) throw new InvalidDataException("No installed game with readable data was found in this " + label + ".");
            var list = string.Join(", ", games.Select(g => g.Id + (string.IsNullOrWhiteSpace(g.Name) || g.Name == g.Id ? "" : " (" + g.Name + ")")));
            if (!string.IsNullOrWhiteSpace(selected))
                return games.FirstOrDefault(g => g.Id.Equals(selected.Trim(), StringComparison.OrdinalIgnoreCase)) ??
                    throw new InvalidDataException("The " + label + " has no game '" + selected + "'. Its games: " + list + ".");
            var named = games.Where(g => SameName(g.Name, gameName) || SameName(g.Id, gameName)).ToList();
            if (named.Count == 1) return named[0];
            if (games.Count == 1) return games[0];
            throw new InvalidDataException("This " + label + " holds several games. Enter the collection game in Local Overrides: " + list + ".");
        }

        // ---- ProtoAchievements (Prototype, AWN protoachievements.js) ----

        // ProtoAchievementsDisplay.ini: [General], then one section per achievement with unlocked=0|1 and
        // unlocked_at=YYYY-MM-DD HH:MM:SS (<slot>) in local time. A line of another shape, or no
        // achievement section at all, is a write caught half way.
        internal static Dictionary<string, KeyValuePair<bool, DateTime?>> ParseProtoAchievements(string text)
        {
            var unlocks = new Dictionary<string, KeyValuePair<bool, DateTime?>>(StringComparer.Ordinal);
            string section = null;
            foreach (var raw in (text ?? "").TrimStart('﻿').Split('\n'))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith(";", StringComparison.Ordinal) || line.StartsWith("#", StringComparison.Ordinal)) continue;
                var header = Regex.Match(line, @"^\[([^\]]+)\]$");
                if (header.Success)
                {
                    section = header.Groups[1].Value.Trim();
                    if (section.Equals("general", StringComparison.OrdinalIgnoreCase)) section = null;
                    else unlocks[section] = new KeyValuePair<bool, DateTime?>(false, null);
                    continue;
                }
                var pair = Regex.Match(line, @"^([^=]+?)\s*=\s*(.*)$");
                if (!pair.Success) throw new InvalidDataException("Not a section, a key=value line or a comment.");
                if (section == null) continue;
                var state = unlocks[section];
                var key = pair.Groups[1].Value.ToLowerInvariant();
                if (key == "unlocked") unlocks[section] = new KeyValuePair<bool, DateTime?>(Regex.IsMatch(pair.Groups[2].Value, "^(?:1|true)$", RegexOptions.IgnoreCase), state.Value);
                else if (key == "unlocked_at") unlocks[section] = new KeyValuePair<bool, DateTime?>(state.Key, ProtoTime(pair.Groups[2].Value));
            }
            if (unlocks.Count == 0) throw new InvalidDataException("No achievement section; retry after the game saves.");
            return unlocks;
        }

        // unlocked_at: local "YYYY-MM-DD HH:MM[:SS]" with a trailing "(slot)", Unix seconds or
        // milliseconds, or an ISO date with its zone; null when empty or unreadable.
        internal static DateTime? ProtoTime(string raw)
        {
            var value = Regex.Replace(raw ?? "", @"\s*\([^)]*\)\s*$", "").Trim();
            if (Regex.IsMatch(value, @"^\d{9,10}$")) return Unix(value);
            if (Regex.IsMatch(value, @"^\d{12,13}$")) return Unix((long.Parse(value, CultureInfo.InvariantCulture) / 1000).ToString(CultureInfo.InvariantCulture));
            var local = Regex.Match(value, @"^(\d{4})-(\d{2})-(\d{2})[ T](\d{2}):(\d{2})(?::(\d{2}))?$");
            if (local.Success)
            {
                int Part(int i) => local.Groups[i].Success ? int.Parse(local.Groups[i].Value, CultureInfo.InvariantCulture) : 0;
                try { return new DateTime(Part(1), Part(2), Part(3), Part(4), Part(5), Part(6), DateTimeKind.Local).ToUniversalTime(); }
                catch (ArgumentOutOfRangeException) { return null; }
            }
            if (Regex.IsMatch(value, @"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}(?::\d{2}(?:\.\d+)?)?(?:Z|[+-]\d{2}:?\d{2})$") &&
                DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var zoned)) return zoned.UtcDateTime;
            return null;
        }

        // ---- Meritline (Grand Theft Auto VI, AWN meritline.js) ----

        // progress.txt where AmericasLauncher's runner sends Meritline (VICTORY_ACH_DIR), then its default
        // %LOCALAPPDATA%\victory\Achievements, then the other recorders; every one that exists is merged.
        internal static IEnumerable<string> MeritlineSaves(string root = null)
        {
            var files = new List<string>();
            var moved = MeritlineLauncherDir();
            if (!string.IsNullOrWhiteSpace(moved)) files.Add(Path.Combine(moved, "progress.txt"));
            files.AddRange(Gta6RecordFiles(root));
            return files;
        }

        private static readonly Dictionary<string, string[]> MeritlineRunners = new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            ["cnf:community"] = new[] { "CnfCommunityFolder", "CNF-Larp-Community" }, ["cnf"] = new[] { "CnfFolder", "CNF-Larp" },
            ["cnf:official"] = new[] { "CnfFolder", "CNF-Larp" }, ["cnf:amd"] = new[] { "CnfAmdFolder", "CNF-Larp-AMD" },
            ["revictory"] = new[] { "ReVIctoryFolder", "victory" }, ["cnf:gimzzy"] = new[] { "", "gimzzylarp" },
            ["vodka"] = new[] { "VodkaInstallDir", "vodka" }, ["lmb"] = new[] { "", "larp-more-better" }, ["minixs"] = new[] { "MiniXsLinkedDir", "minixs" },
            ["victory-bogdy"] = new[] { "", "VIctoryBogdy" }, ["darner"] = new[] { "DarnerFolder", "darner" }, ["foxhound"] = new[] { "FoxHoundFolder", @"AmericasLauncher\foxhound" },
        };

        // The folder AmericasLauncher's selected runner gives Meritline: launch-options.json Env,
        // overridden by the last literal $env:VICTORY_ACH_DIR assignment of the runner's bin\launch.ps1.
        private static string MeritlineLauncherDir()
        {
            if (string.IsNullOrWhiteSpace(Local)) return "";
            var home = Path.Combine(Local, "AmericasLauncher");
            var config = JsonObject(Path.Combine(home, "config.json"), 64 * 1024);
            if (config == null) return "";
            var id = ((string)config["OneClickRunnerId"] ?? (string)config["SelectedRunnerId"] ?? "").ToLowerInvariant();
            if (!MeritlineRunners.TryGetValue(id, out var runner)) return "";
            var named = runner[0].Length > 0 ? (string)config[runner[0]] : null;
            var runnerRoot = !string.IsNullOrWhiteSpace(named) && Path.IsPathRooted(named.Trim()) ? named.Trim() : Path.Combine(Local, runner[1]);
            // runners.<id>.env, or <id>.Env before AmericasLauncher 1.9.
            var options = JsonObject(Path.Combine(home, "launch-options.json"), 1024 * 1024);
            var saved = (options?["runners"] as JObject)?[id] as JObject ?? options?[id] as JObject;
            var env = saved?["env"] as JObject ?? saved?["Env"] as JObject;
            var value = (string)env?.Properties().FirstOrDefault(p => p.Name.Equals("VICTORY_ACH_DIR", StringComparison.OrdinalIgnoreCase))?.Value ?? "";
            var script = Path.Combine(runnerRoot, "bin", "launch.ps1");
            try
            {
                if (File.Exists(script) && new FileInfo(script).Length <= 64 * 1024)
                {
                    var assignment = File.ReadAllLines(script).LastOrDefault(l => Regex.IsMatch(l, @"^\s*\$env:VICTORY_ACH_DIR\s*=", RegexOptions.IgnoreCase));
                    if (assignment != null)
                    {
                        var literal = Regex.Match(assignment, @"^\s*\$env:VICTORY_ACH_DIR\s*=\s*(['""])([^'""$`]+)\1\s*$", RegexOptions.IgnoreCase);
                        var joined = Regex.Match(assignment, @"^\s*\$env:VICTORY_ACH_DIR\s*=\s*Join-Path\s+\$here\s+(['""])([^'""$`]+)\1\s*$", RegexOptions.IgnoreCase);
                        if (literal.Success) value = literal.Groups[2].Value;
                        else if (joined.Success) value = Path.Combine(runnerRoot, "bin", joined.Groups[2].Value);
                    }
                }
                return string.IsNullOrWhiteSpace(value) || value.IndexOfAny(Path.GetInvalidPathChars()) >= 0 ? "" : Path.GetFullPath(Path.Combine(runnerRoot, value.Trim()));
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException) { return ""; }
        }

        // progress.txt as Meritline's Progress::from_text reads it: a "#" header, then "<id> <percent>
        // <unix>" rows (time 0 while locked); a repeated id keeps the highest percent and the earliest
        // unlock. Text with neither header nor row is not Meritline's.
        internal static Dictionary<int, KeyValuePair<int, long>> ParseMeritline(string text, int count)
        {
            var progress = new Dictionary<int, KeyValuePair<int, long>>();
            text = string.Join("\n", Gta6Rows((text ?? "").TrimStart('\uFEFF')));
            var header = false;
            foreach (var raw in (text ?? "").TrimStart('﻿').Split('\n'))
            {
                var line = raw.Trim();
                if (line.StartsWith("#", StringComparison.Ordinal)) { header = true; continue; }
                var row = Regex.Match(line, @"^(\d{1,9})\s+(\d{1,9})(?:\s+(\d{1,12})(?:\s+imported)?)?$");
                if (!row.Success) continue;
                var id = int.Parse(row.Groups[1].Value, CultureInfo.InvariantCulture);
                var percent = Math.Min(int.Parse(row.Groups[2].Value, CultureInfo.InvariantCulture), 100);
                var time = row.Groups[3].Success ? long.Parse(row.Groups[3].Value, CultureInfo.InvariantCulture) : 0;
                if (time == 1) time = 0; // the SumoNoir mod's unknown time
                if (id < 1 || id > count) continue;
                var known = progress.TryGetValue(id, out var k) ? k : new KeyValuePair<int, long>(0, 0);
                progress[id] = new KeyValuePair<int, long>(Math.Max(known.Key, percent), time == 0 ? known.Value : known.Value == 0 ? time : Math.Min(known.Value, time));
            }
            if (!header && progress.Count == 0) throw new InvalidDataException("No Meritline header and no progress row.");
            return progress;
        }

        // ---- XEXRecomp (Xbox 360, AWN x360RecompFormats.js / x360RecompDiscovery.js) ----

        // <exe folder>\hdd\achievements.bin: 16-byte records of a u32 id, four unused bytes and a u64 unix
        // time, little-endian; a size that is not whole records is a torn write.
        internal static Dictionary<string, DateTime?> ParseXexRecompBin(byte[] buffer)
        {
            if (buffer == null || buffer.Length % 16 != 0) throw new InvalidDataException("achievements.bin is not whole records; retry after the game saves.");
            var unlocked = new Dictionary<string, DateTime?>(StringComparer.Ordinal);
            for (var at = 0; at < buffer.Length; at += 16)
            {
                var id = BitConverter.ToUInt32(buffer, at).ToString(CultureInfo.InvariantCulture);
                var seconds = BitConverter.ToUInt64(buffer, at + 8);
                var time = seconds <= 4102444800UL ? Unix(seconds.ToString(CultureInfo.InvariantCulture)) : null;
                if (!unlocked.TryGetValue(id, out var previous) || (time.HasValue && (!previous.HasValue || time < previous))) unlocked[id] = time ?? previous;
            }
            return unlocked;
        }

        // The title of a XEX2 header (execution info, optional header 0x00040006); null when unreadable.
        internal static string XexTitleId(string file)
        {
            try
            {
                if (!File.Exists(file)) return null;
                using (var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    var head = new byte[0x18];
                    if (stream.Read(head, 0, head.Length) != head.Length || Encoding.ASCII.GetString(head, 0, 4) != "XEX2") return null;
                    var size = NativeTrophyReader.U32(head, 0x08);
                    if (size < 0x18 || size > 16 * 1024 * 1024 || size > stream.Length) return null;
                    var header = new byte[size];
                    stream.Position = 0;
                    if (stream.Read(header, 0, header.Length) != header.Length) return null;
                    var count = NativeTrophyReader.U32(header, 0x14);
                    if (count > 4096 || 0x18 + count * 8L > header.Length) return null;
                    for (var i = 0; i < count; i++)
                    {
                        if (NativeTrophyReader.U32(header, 0x18 + i * 8) != 0x00040006) continue;
                        var at = NativeTrophyReader.U32(header, 0x1c + i * 8);
                        return at + 0x10L <= header.Length ? NativeTrophyReader.U32(header, (int)at + 0x0c).ToString("X8", CultureInfo.InvariantCulture) : null;
                    }
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
            return null;
        }

        // XEXRecomp names no title in its file: the game's assets\default.xex, else the one title the
        // runtime keeps saves for (hdd\hdd\Content\<XUID>\<TITLEID>), else "boot: title" in its newest logs.
        internal static string XexRecompTitle(string root)
        {
            var fromXex = XexTitleId(Path.Combine(root, "assets", "default.xex"));
            if (fromXex != null) return fromXex;
            var titles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var content = Path.Combine(root, "hdd", "hdd", "Content");
            try
            {
                if (Directory.Exists(content))
                    foreach (var profile in Directory.EnumerateDirectories(content).Where(d => Regex.IsMatch(Path.GetFileName(d), "^[0-9a-fA-F]{16}$")).Take(64))
                        foreach (var title in Directory.EnumerateDirectories(profile).Where(d => Regex.IsMatch(Path.GetFileName(d), "^[0-9a-fA-F]{8}$")).Take(64))
                            titles.Add(Path.GetFileName(title).ToUpperInvariant());
                if (titles.Count == 1) return titles.First();
                foreach (var log in Files(Path.Combine(root, "logs"), "*.log", 0).OrderByDescending(File.GetLastWriteTimeUtc).Take(4))
                {
                    var head = new byte[(int)Math.Min(256 * 1024, new FileInfo(log).Length)];
                    using (var stream = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) stream.Read(head, 0, head.Length);
                    var match = Regex.Match(Encoding.GetEncoding("ISO-8859-1").GetString(head), @"boot: title ([0-9A-F]{8})\b", RegexOptions.IgnoreCase);
                    if (match.Success) return match.Groups[1].Value.ToUpperInvariant();
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
            return null;
        }

        // ---- PS4 ports: GOW3rehooked, Lantern Engine (AWN ps4Recomp.js, ps4RecompLantern.js) ----

        internal static bool IsRehooked(string root) => Directory.Exists(Path.Combine(root, "_rehooked_")) && File.Exists(Path.Combine(root, "eboot.bin"));

        // trophies.txt and the two records np_trophy.cpp merges in when it was locked: trophies.pending
        // and trophies.pending.d\<n>. All are lists of trophy ids, without times.
        internal static List<string> RehookedFiles(string root)
        {
            var saves = Path.Combine(root, "_rehooked_", "saves");
            var files = new List<string> { Path.Combine(saves, "trophies.txt"), Path.Combine(saves, "trophies.pending") };
            files.AddRange(Files(Path.Combine(saves, "trophies.pending.d"), "*", 0).Where(f => Regex.IsMatch(Path.GetFileName(f), @"^(?:0|[1-9]\d?)$")));
            return files;
        }

        // Lantern Engine (the Bloodborne PS4 recompilation): package.json naming the lantern engine and
        // a version, with its bb-probe runtime in engine\out (older builds: out).
        internal static bool IsLantern(string root)
        {
            var package = JsonObject(Path.Combine(root, "package.json"), 64 * 1024);
            if (package == null || !Regex.IsMatch((string)package["engine"] ?? "", @"^lantern(?:[-_][a-z0-9._-]+)?$", RegexOptions.IgnoreCase) ||
                !Regex.IsMatch((string)package["version"] ?? "", @"^v?\d+\.\d+\.\d+")) return false;
            return LanternRuntime(root) != null;
        }

        private static string LanternRuntime(string root) => new[] { Path.Combine(root, "engine", "out"), Path.Combine(root, "out") }
            .FirstOrDefault(f => File.Exists(Path.Combine(f, "bb-probe.exe")) || File.Exists(Path.Combine(f, "bb-probe")));

        // { game dump, user folder } as the engine sees them, from its launcher's settings.json
        // (%APPDATA%\Lantern Engine, bbport-launcher before): extra_env BB_*_DIR, user_dir, the selected
        // player profile and game_dir, else engine\out\game_dir.txt. Settings naming another package give none.
        internal static string[] LanternDirs(string root)
        {
            var settingsFile = new[] { "Lantern Engine", "bbport-launcher" }.Select(f => Path.Combine(Roaming ?? "", f, "settings.json")).FirstOrDefault(File.Exists);
            var values = (settingsFile != null ? JsonObject(settingsFile, 64 * 1024) : null) ?? new JObject();
            string Resolve(string value)
            {
                if (string.IsNullOrWhiteSpace(value)) return "";
                var expanded = Environment.ExpandEnvironmentVariables(value.Trim());
                try { return expanded.IndexOfAny(Path.GetInvalidPathChars()) >= 0 ? "" : Path.GetFullPath(Path.Combine(root, expanded)); }
                catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException || ex is PathTooLongException) { return ""; }
            }
            var portDir = Resolve((string)values["port_dir"]);
            if (portDir.Length > 0 && !portDir.TrimEnd('\\', '/').Equals(Path.GetFullPath(root).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase)) return new[] { "", "" };
            var extra = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (Match m in Regex.Matches((string)values["extra_env"] ?? "", @"(?:^|\s)(BB_(?:GAME|USER|DATA)_DIR)=(?:""([^""]*)""|'([^']*)'|(\S+))"))
                extra[m.Groups[1].Value] = m.Groups[2].Success ? m.Groups[2].Value : m.Groups[3].Success ? m.Groups[3].Value : m.Groups[4].Value;
            string Pick(params string[] candidates) => candidates.Select(Resolve).FirstOrDefault(v => v.Length > 0) ?? "";
            string Extra(string key) => extra.TryGetValue(key, out var v) ? v : null;
            var dataDir = Pick(Extra("BB_DATA_DIR")); if (dataDir.Length == 0) dataDir = root;
            var savesDir = Pick((string)values["user_dir"]); if (savesDir.Length == 0) savesDir = Path.Combine(dataDir, "user");
            var listed = ((string)values["player_profiles"] ?? "").Split('|').Select(n => n.Trim()).Where(n => n.Length > 0).ToList();
            var selected = (string)values["player_profile"] ?? "";
            var known = listed.FirstOrDefault(n => n.Equals(selected, StringComparison.OrdinalIgnoreCase));
            var profile = known == null || known.Equals("main", StringComparison.OrdinalIgnoreCase) ? "" : known;
            if (profile.Length > 0 && !Regex.IsMatch(profile, @"^[\p{L}\p{N} _-]{1,32}$")) return new[] { "", "" };
            var userDir = Pick(Extra("BB_USER_DIR"));
            if (userDir.Length == 0) userDir = profile.Length > 0 ? Path.Combine(savesDir, "profiles", profile) : savesDir;
            var runtime = LanternRuntime(root);
            var remembered = "";
            var gameDirFile = runtime == null ? null : Path.Combine(runtime, "game_dir.txt");
            if (gameDirFile != null && File.Exists(gameDirFile) && new FileInfo(gameDirFile).Length <= 8 * 1024)
                remembered = Text(gameDirFile).Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0) ?? "";
            return new[] { Pick(Extra("BB_GAME_DIR"), (string)values["game_dir"], remembered), userDir };
        }

        // The trophy set a game unlocks into: set 0, else the only one (AWN ps4RecompSchema trophySets).
        internal static string DefaultTrophySet(string gameDir)
        {
            if (string.IsNullOrWhiteSpace(gameDir)) return null;
            var sets = Files(Path.Combine(gameDir, "sce_sys", "trophy"), "trophy*.trp", 0).Where(f => Regex.IsMatch(Path.GetFileName(f), @"^trophy\d{2}\.trp$", RegexOptions.IgnoreCase)).ToList();
            return sets.FirstOrDefault(f => Path.GetFileName(f).Equals("trophy00.trp", StringComparison.OrdinalIgnoreCase)) ?? (sets.Count == 1 ? sets[0] : null);
        }

        // Uncharted ports (#266): the folder a launcher names for one game dumped on its own
        // (game_dir_u1, or BB/GOW3_GAME_DIR_U1 in extra_env), from the port's own settings files.
        internal static string UnchartedOwnDump(string root, string game)
        {
            var files = new[] { "launcher_settings.json", "settings.json", "launcher.json", Path.Combine("launcher", "settings.json"), Path.Combine("user", "launcher.json"),
                Path.Combine("data", "launcher.json"), Path.Combine("data", "settings.json"), Path.Combine("user", "launcher_settings.json") }.Select(f => Path.Combine(root, f)).ToList();
            if (!string.IsNullOrWhiteSpace(Roaming)) files.Add(Path.Combine(Roaming, "uncharted-launcher", "settings.json"));
            foreach (var file in files)
            {
                var values = JsonObject(file, 256 * 1024);
                if (values == null) continue;
                var extra = (string)values["extra_env"] ?? "";
                var variable = Regex.Match(extra, @"(?:^|\s)(?:BB|GOW3)_GAME_DIR_" + game.ToUpperInvariant() + @"=(?:""([^""]*)""|'([^']*)'|(\S+))");
                var value = variable.Success ? (variable.Groups[1].Success ? variable.Groups[1].Value : variable.Groups[2].Success ? variable.Groups[2].Value : variable.Groups[3].Value) : (string)values["game_dir_" + game];
                if (string.IsNullOrWhiteSpace(value) || value.IndexOfAny(Path.GetInvalidPathChars()) >= 0) continue;
                var dir = Path.GetFullPath(Path.Combine(root, Environment.ExpandEnvironmentVariables(value.Trim())));
                if (Directory.Exists(Path.Combine(dir, "sce_sys", "trophy"))) return dir;
            }
            return null;
        }

        // ---- PS3 Recomp sets kept beside the unlock JSON (#263) or copied to dev_hdd0 (#280) ----

        // TROP.SFM of each console trophy set a port keeps in <gamedata>/trophies/<NPWR>_NN, or copies to
        // <gamedata>/dev_hdd0/home/<user>/trophy/<NPWR>_NN; read only when the set has its unlock JSON.
        internal static List<string> Ps3SetDefinitions(string root, IEnumerable<string> saves)
        {
            var jsons = new HashSet<string>(saves.Where(File.Exists).Select(f => Regex.Match(Path.GetFileName(f), @"^NPWR\d{5}", RegexOptions.IgnoreCase).Value.ToUpperInvariant()).Where(v => v.Length > 0));
            var found = new List<string>();
            foreach (var folder in Ps3TrophyFolders(root))
            {
                var dirs = new List<string>();
                try
                {
                    if (Directory.Exists(folder)) dirs.AddRange(Directory.EnumerateDirectories(folder).Take(64));
                    var home = Path.Combine(Path.GetDirectoryName(folder) ?? folder, "dev_hdd0", "home");
                    if (Directory.Exists(home))
                        foreach (var user in Directory.EnumerateDirectories(home).Where(d => Regex.IsMatch(Path.GetFileName(d), @"^\d+$")).Take(16))
                            if (Directory.Exists(Path.Combine(user, "trophy"))) dirs.AddRange(Directory.EnumerateDirectories(Path.Combine(user, "trophy")).Take(64));
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                foreach (var dir in dirs.Where(d => Regex.IsMatch(Path.GetFileName(d), @"^NPWR\d{5}_\d{2}$", RegexOptions.IgnoreCase)))
                    if (File.Exists(Path.Combine(dir, "TROPCONF.SFM")) && File.Exists(Path.Combine(dir, "TROP.SFM")) && jsons.Contains(Path.GetFileName(dir).Substring(0, 9).ToUpperInvariant()))
                        found.Add(Path.Combine(dir, "TROP.SFM"));
            }
            return found.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        // The runtime's trophies folders: the declared one, gamedata/trophies, user/trophies and, in a
        // launcher port, game/gamedata/trophies (#280).
        private static List<string> Ps3TrophyFolders(string root)
        {
            var folders = new List<string>();
            var declared = Ps3LaunchTrophiesFolder(root);
            if (declared != null) folders.Add(declared);
            folders.Add(Path.Combine(root, "gamedata", "trophies"));
            folders.Add(Path.Combine(root, "user", "trophies"));
            folders.Add(Path.Combine(root, "game", "gamedata", "trophies"));
            return folders.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        // ---- EVAC collection launcher (AWN ps4RecompEvac.js, x360RecompCollections.js) ----

        internal static bool IsEvac(string root) => File.Exists(Path.Combine(root, "EVAC PC LABEL.exe")) &&
            (File.Exists(Path.Combine(root, "release.json")) || File.Exists(Path.Combine(root, "games", "catalogue.json")));

        // The PS4 and Xbox 360 games of an EVAC folder whose original dump can be read: its catalogue
        // (games\catalogue.json, release.json once packaged), each dump game-data\<id> unless config.ini
        // moves it (game.<id>.data_dir).
        internal static List<NativeCollectionEntry> EvacGames(string root)
        {
            var games = new List<NativeCollectionEntry>();
            if (!IsEvac(root)) return games;
            var release = File.Exists(Path.Combine(root, "release.json"));
            var data = JsonObject(release ? Path.Combine(root, "release.json") : Path.Combine(root, "games", "catalogue.json"), 4 * 1024 * 1024);
            if (data == null) return games;
            bool Token(string value) => value != null && Regex.IsMatch(value, "^[a-z0-9_-]{1,64}$", RegexOptions.IgnoreCase);
            var entries = new List<JObject>();
            if (release)
            {
                var files = (data["files"] as JArray ?? new JArray()).OfType<JObject>().ToList();
                foreach (var id in (data["games"] as JArray ?? new JArray()).Select(t => t.Type == JTokenType.String ? (string)t : null).Where(Token))
                {
                    var runtimes = files.Where(f => (string)f["role"] == "runtime" && new[] { "xbox360", "ps4", "ps2" }.Any(b => (string)f["path"] == "runtime/" + b + "/" + id + ".exe")).ToList();
                    if (runtimes.Count == 1)
                        entries.Add(new JObject { ["id"] = id, ["name"] = id, ["backend"] = ((string)runtimes[0]["path"]).Split('/')[1], ["integrated"] = true, ["dataDirectory"] = "game-data/" + id });
                }
            }
            else entries.AddRange((data["games"] as JArray ?? new JArray()).OfType<JObject>());
            var ini = File.Exists(Path.Combine(root, "user-data", "config.ini")) ? Path.Combine(root, "user-data", "config.ini") : Path.Combine(root, "config.ini");
            var settings = ReadSectionIni(ini);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in entries.Take(128))
            {
                var id = entry["id"]?.Type == JTokenType.String ? (string)entry["id"] : null;
                var backend = (string)entry["backend"];
                if (!Token(id) || (backend != "ps4" && backend != "xbox360") || (bool?)entry["integrated"] != true || (bool?)entry["comingSoon"] == true || !seen.Add(id)) continue;
                var gameDir = settings.TryGetValue("game." + id.ToLowerInvariant() + ".data_dir", out var configured) ? SafeRelative(root, configured, true) : SafeRelative(root, (string)entry["dataDirectory"], false);
                if (string.IsNullOrWhiteSpace(gameDir)) continue;
                var name = ((string)entry["name"] ?? "").Trim();
                var game = new NativeCollectionEntry { Id = id, Name = name.Length > 0 ? name : id, Backend = backend, GameDir = gameDir, UserBase = Path.Combine(root, "user-data", id) };
                if (backend == "ps4") { game.TitleId = SfoTitleId(Path.Combine(gameDir, "sce_sys", "param.sfo")); if (game.TitleId == null) continue; }
                else { game.TitleId = XexTitleId(Path.Combine(gameDir, "default.xex")); if (game.TitleId == null) continue; }
                games.Add(game);
            }
            // Two Xbox 360 entries of one title cannot be told apart: both are refused.
            return games.Where(g => g.Backend != "xbox360" || games.Count(o => o.Backend == "xbox360" && o.TitleId == g.TitleId) == 1).ToList();
        }

        // A catalogue path kept inside root (no drive, no "..") or, from config.ini, any folder the launcher would open.
        private static string SafeRelative(string root, string value, bool allowRooted)
        {
            if (string.IsNullOrWhiteSpace(value) || value.IndexOfAny(Path.GetInvalidPathChars()) >= 0 || value.IndexOf(':') >= 0 && !allowRooted) return "";
            var parts = value.Split('\\', '/');
            if (!allowRooted && (Path.IsPathRooted(value) || parts.Any(p => p.Length == 0 || p == "." || p == ".."))) return "";
            try { return Path.GetFullPath(Path.Combine(root, value.Trim())); }
            catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException || ex is PathTooLongException) { return ""; }
        }

        // An ini as "section.key" -> value, keys in lower case; empty when unreadable.
        private static Dictionary<string, string> ReadSectionIni(string file)
        {
            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            string text;
            try { text = File.Exists(file) && new FileInfo(file).Length <= 4 * 1024 * 1024 ? Text(file) : ""; }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { return values; }
            var section = "";
            foreach (var raw in text.Split('\n'))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith(";", StringComparison.Ordinal) || line.StartsWith("#", StringComparison.Ordinal)) continue;
                var heading = Regex.Match(line, @"^\[([^\[\]=]+)\]$");
                if (heading.Success) { section = heading.Groups[1].Value.Trim().ToLowerInvariant(); continue; }
                var at = line.IndexOf('=');
                if (section.Length > 0 && at > 0) values[section + "." + line.Substring(0, at).Trim().ToLowerInvariant()] = line.Substring(at + 1).Trim();
            }
            return values;
        }

        // TITLE_ID of a PS4 param.sfo ("\0PSF": key and data tables, 16-byte entries).
        internal static string SfoTitleId(string file)
        {
            try
            {
                if (!File.Exists(file) || new FileInfo(file).Length > 1024 * 1024) return null;
                var b = File.ReadAllBytes(file);
                if (b.Length < 20 || b[0] != 0 || b[1] != 'P' || b[2] != 'S' || b[3] != 'F') return null;
                var keys = BitConverter.ToUInt32(b, 8); var values = BitConverter.ToUInt32(b, 12); var count = BitConverter.ToUInt32(b, 16);
                for (var i = 0; i < count && 20 + i * 16 + 16 <= b.Length; i++)
                {
                    var at = 20 + i * 16;
                    var keyAt = (int)(keys + BitConverter.ToUInt16(b, at));
                    var length = (int)BitConverter.ToUInt32(b, at + 4);
                    var dataAt = (int)(values + BitConverter.ToUInt32(b, at + 12));
                    if (keyAt < 0 || keyAt >= b.Length || dataAt < 0 || length < 0 || dataAt + length > b.Length) return null;
                    var end = Array.IndexOf(b, (byte)0, keyAt);
                    if (end < 0 || Encoding.ASCII.GetString(b, keyAt, end - keyAt) != "TITLE_ID") continue;
                    var title = Encoding.ASCII.GetString(b, dataAt, length).TrimEnd('\0');
                    return Regex.IsMatch(title, @"^[A-Z]{4}\d{5}$") ? title : null;
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException) { }
            return null;
        }

        // Every profile's unlocks.bin of one PS4 game's trophy set: the committed file, and the one a
        // write in progress keeps under .kt-transactions until it is committed.
        internal static List<string> EvacPs4UnlockFiles(NativeCollectionEntry game, int slot)
        {
            var files = new List<string>();
            var service = "service-" + slot.ToString(CultureInfo.InvariantCulture);
            foreach (var profile in Subfolders(game.UserBase).Where(d => Regex.IsMatch(Path.GetFileName(d), "^[a-z0-9_-]{1,64}$", RegexOptions.IgnoreCase)).Take(128))
            {
                var trophy = Path.Combine(profile, "profiles", "1000", game.TitleId, "trophy");
                files.Add(Path.Combine(trophy, service, "unlocks.bin"));
                files.Add(Path.Combine(trophy, ".kt-transactions", service, "work", "unlocks.bin"));
            }
            return files;
        }

        // An Xbox 360 game's ReXGlue lists, one per profile, "default" first.
        internal static List<string> EvacX360ProfileFiles(NativeCollectionEntry game)
        {
            var names = Subfolders(game.UserBase).Select(Path.GetFileName).Where(n => Regex.IsMatch(n, "^[a-z0-9_-]{1,64}$", RegexOptions.IgnoreCase)).Take(128).ToList();
            return new[] { "default" }.Concat(names.Where(n => !n.Equals("default", StringComparison.OrdinalIgnoreCase)).OrderBy(n => n, StringComparer.Ordinal))
                .Select(n => Path.Combine(game.UserBase, n, "achievements", game.TitleId + ".toml")).ToList();
        }

        private static IEnumerable<string> Subfolders(string folder)
        {
            try { return Directory.Exists(folder) ? Directory.EnumerateDirectories(folder).Take(256).Where(d => (File.GetAttributes(d) & FileAttributes.ReparsePoint) == 0).ToList() : new List<string>(); }
            catch (IOException) { return new string[0]; }
            catch (UnauthorizedAccessException) { return new string[0]; }
        }

        // One unlocks.bin: 64-byte "KTTRP001" records (u32 id at 40, u32 0 at 44, u64 microseconds since
        // 1970 at 48, sequence number at 56, CRC32 of the first 60 bytes at 60). A record that does not
        // check out is a file being written: null, never a partial answer.
        internal static Dictionary<string, DateTime?> ParseEvacUnlocks(byte[] buffer)
        {
            if (buffer == null || buffer.Length > 64 * 128) return null;
            var unlocked = new Dictionary<string, DateTime?>(StringComparer.Ordinal);
            for (var at = 0; at + 64 <= buffer.Length; at += 64)
            {
                var id = BitConverter.ToUInt32(buffer, at + 40);
                var micros = BitConverter.ToUInt64(buffer, at + 48);
                var valid = Encoding.ASCII.GetString(buffer, at, 8) == "KTTRP001" && id < 128 && BitConverter.ToUInt32(buffer, at + 44) == 0 &&
                    micros > 0 && micros <= 8640000000000000000UL && BitConverter.ToUInt32(buffer, at + 56) == at / 64 + 1 &&
                    BitConverter.ToUInt32(buffer, at + 60) == Crc32(buffer, at, 60);
                if (!valid) return null;
                var key = id.ToString(CultureInfo.InvariantCulture);
                if (!unlocked.ContainsKey(key)) unlocked[key] = Unix((micros / 1000000UL).ToString(CultureInfo.InvariantCulture));
            }
            return unlocked;
        }

        private static uint[] _crcTable;
        private static uint Crc32(byte[] data, int offset, int length)
        {
            var table = _crcTable;
            if (table == null)
            {
                table = new uint[256];
                for (uint i = 0; i < 256; i++)
                {
                    var c = i;
                    for (var k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
                    table[i] = c;
                }
                _crcTable = table;
            }
            var crc = 0xFFFFFFFFu;
            for (var i = offset; i < offset + length; i++) crc = table[(crc ^ data[i]) & 0xFF] ^ (crc >> 8);
            return crc ^ 0xFFFFFFFFu;
        }

        // ---- COGBox (Gears of War collection, AWN x360RecompCollections.js) ----

        private static readonly string[][] CogboxGames =
        {
            new[] { "4D5307D5", "Gears1", "gears1", "Gears of War", "gow1.exe", "port" },
            new[] { "4D53082D", "Gears2", "gears2", "Gears of War 2", "gow2.exe", "port-tu6", "port-disc" },
            new[] { "4D5308AB", "Gears3", "gears3", "Gears of War 3", "gow3.exe", "port-tu6", "port-disc" },
            new[] { "4D530A26", "Judgment", "judgment", "Gears of War: Judgment", "gowj.exe", "port" },
        };

        private static bool IsProgram(string file)
        {
            try
            {
                if (!File.Exists(file) || (File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0) return false;
                using (var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) return stream.ReadByte() == 'M' && stream.ReadByte() == 'Z';
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { return false; }
        }

        // The COGBox folder of root (the collection itself, or one of its game folders) and, for a game
        // folder, that game's key.
        internal static string[] CogboxLocation(string root)
        {
            if (string.IsNullOrWhiteSpace(root)) return null;
            if (IsProgram(Path.Combine(root, "CogBox.exe"))) return new[] { root, "" };
            var game = CogboxGames.FirstOrDefault(g => g[1].Equals(Path.GetFileName(root.TrimEnd('\\', '/')), StringComparison.OrdinalIgnoreCase));
            var parent = Path.GetDirectoryName(root.TrimEnd('\\', '/'));
            return game != null && parent != null && IsProgram(Path.Combine(parent, "CogBox.exe")) ? new[] { parent, game[2] } : null;
        }

        // Installed COGBox games: a port executable and one of its catalogue export, its own default.xex
        // or a saved list (releases ship every slot).
        internal static List<NativeCollectionEntry> CogboxEntries(string collection, string only)
        {
            var settings = ReadSectionIni(Path.Combine(collection, "CogBox.ini"));
            var games = new List<NativeCollectionEntry>();
            foreach (var g in CogboxGames.Where(g => string.IsNullOrEmpty(only) || g[2] == only))
            {
                var installRoot = Path.Combine(collection, g[1]);
                var ports = g.Skip(5).Select(folder => Path.Combine(installRoot, folder, g[4])).ToList();
                foreach (var key in new[] { "porttu", "portdisc" })
                    if (settings.TryGetValue(g[2] + "." + key, out var custom)) { var path = SafeRelative(collection, custom, true); if (path.Length > 0) ports.Add(path); }
                if (!ports.Any(IsProgram)) continue;
                var catalog = CogboxCatalogFile(collection, g[0]);
                var hasCatalog = File.Exists(catalog) && TryCogboxCatalog(catalog, g[0]) != null;
                var configured = settings.TryGetValue(g[2] + ".gamefolder", out var folderValue) ? SafeRelative(collection, folderValue, true) : "";
                var hasXex = new[] { configured.Length > 0 ? Path.Combine(configured, "default.xex") : null, Path.Combine(installRoot, "game", "extracted", "default.xex") }
                    .Any(f => f != null && XexTitleId(f) == g[0]);
                if (!hasCatalog && !hasXex && !CogboxProfileFiles(installRoot, g[0]).Any(File.Exists)) continue;
                games.Add(new NativeCollectionEntry { Id = g[2], Name = g[3], Backend = "xbox360", GameDir = installRoot, UserBase = installRoot, TitleId = g[0] });
            }
            return games;
        }

        internal static string CogboxCatalogFile(string collection, string titleId) => Path.Combine(collection, "achievements", titleId, "catalog.txt");

        // Profiles user (the default) and user-p<N>, each holding achievements\<TITLEID>.toml.
        internal static List<string> CogboxProfileFiles(string installRoot, string titleId)
        {
            var names = Subfolders(installRoot).Select(Path.GetFileName).Where(n => Regex.IsMatch(n, @"^user(?:-p(?:[2-9]|[1-9]\d+))?$", RegexOptions.IgnoreCase)).Take(128).ToList();
            var others = names.Where(n => !n.Equals("user", StringComparison.OrdinalIgnoreCase))
                .OrderBy(n => int.Parse(n.Substring(n.LastIndexOf('p') + 1), CultureInfo.InvariantCulture)).ToList();
            return new[] { "user" }.Concat(others).Select(n => Path.Combine(installRoot, n, "achievements", titleId + ".toml")).ToList();
        }

        private static List<NativeAchievement> TryCogboxCatalog(string file, string titleId)
        {
            try { return CogboxCatalog(file, titleId); }
            catch (Exception ex) when (ex is IOException || ex is InvalidDataException || ex is UnauthorizedAccessException) { return null; }
        }

        // COGBox's exported catalogue: "# COGBox achievement catalog 1", title=, game=, language=, then
        // one [achievement] block per entry (id, label, description, unachieved, gamerscore, flags,
        // image). Anything else is refused: a half-written export is read again later.
        internal static List<NativeAchievement> CogboxCatalog(string file, string titleId)
        {
            if (new FileInfo(file).Length > 1024 * 1024) throw new InvalidDataException("The COGBox catalog is too large.");
            var lines = Text(file).Split('\n').Select(l => l.TrimEnd('\r')).ToList();
            if (lines.Count == 0 || lines[0] != "# COGBox achievement catalog 1") throw new InvalidDataException("Not a COGBox achievement catalog.");
            var header = new Dictionary<string, string>(StringComparer.Ordinal);
            var rows = new List<Dictionary<string, string>>();
            var current = header;
            foreach (var line in lines.Skip(1))
            {
                if (line.Trim().Length == 0 || line.StartsWith("#", StringComparison.Ordinal)) continue;
                if (line == "[achievement]") { current = new Dictionary<string, string>(StringComparer.Ordinal); rows.Add(current); continue; }
                var at = line.IndexOf('=');
                if (at < 1 || current.ContainsKey(line.Substring(0, at))) throw new InvalidDataException("Incomplete or duplicate COGBox catalog field.");
                current[line.Substring(0, at)] = Regex.Replace(line.Substring(at + 1), @"\\(\\|n)", m => m.Groups[1].Value == "n" ? "\n" : "\\");
            }
            var title = (header.TryGetValue("title", out var t) ? t : "");
            if (title.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) title = title.Substring(2);
            if (!title.Equals(titleId, StringComparison.OrdinalIgnoreCase) || !header.TryGetValue("game", out var game) || game.Trim().Length == 0 ||
                !header.TryGetValue("language", out var language) || !Regex.IsMatch(language, @"^\d+$") || rows.Count == 0)
                throw new InvalidDataException("COGBox catalog of another title or without entries.");
            uint Number(Dictionary<string, string> row, string key)
            {
                if (!row.TryGetValue(key, out var value) || !Regex.IsMatch(value, @"^\d{1,10}$") || !uint.TryParse(value, out var n)) throw new InvalidDataException("Invalid COGBox catalog number.");
                return n;
            }
            var seen = new HashSet<uint>();
            var icons = Path.Combine(Path.GetDirectoryName(file), "icons");
            return rows.Select(row =>
            {
                var id = Number(row, "id");
                if (id == 0 || !seen.Add(id) || !row.TryGetValue("label", out var label) || label.Trim().Length == 0 || !row.ContainsKey("description") || !row.ContainsKey("unachieved"))
                    throw new InvalidDataException("Duplicate or incomplete COGBox achievement.");
                var flags = Number(row, "flags");
                Number(row, "image");
                var icon = Path.Combine(icons, id.ToString(CultureInfo.InvariantCulture) + ".png");
                return new NativeAchievement
                {
                    Id = id.ToString(CultureInfo.InvariantCulture), Name = label.Trim(),
                    Description = (row["description"].Trim().Length > 0 ? row["description"] : row["unachieved"]).Trim(),
                    Points = (int)Number(row, "gamerscore"), Hidden = (flags & 0x8) == 0, Icon = IsWholePng(icon) ? icon : null
                };
            }).ToList();
        }

        private static bool IsWholePng(string file)
        {
            try
            {
                if (!File.Exists(file)) return false;
                var info = new FileInfo(file);
                if (info.Length < 33 || info.Length > 8 * 1024 * 1024 || (info.Attributes & FileAttributes.ReparsePoint) != 0) return false;
                var bytes = File.ReadAllBytes(file);
                return bytes[0] == 0x89 && bytes[1] == 'P' && bytes[2] == 'N' && bytes[3] == 'G' && Encoding.ASCII.GetString(bytes, bytes.Length - 8, 4) == "IEND";
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { return false; }
        }

        // ---- RecompLauncher's own achievements (AWN recompAchievements.js, util/recompLauncher.js) ----

        internal static string RecompLauncherData => string.IsNullOrWhiteSpace(Roaming) ? null : Path.Combine(Roaming, "com.recomplauncher.app");

        private static readonly object LibraryGate = new object();
        private static string _libraryStamp;
        private static Dictionary<string, KeyValuePair<string, string>> _library;

        // library.json's installs as id -> (folder, name), parsed again only when the file changes.
        private static Dictionary<string, KeyValuePair<string, string>> RecompLibrary(string dataDir)
        {
            var empty = new Dictionary<string, KeyValuePair<string, string>>(StringComparer.Ordinal);
            var file = dataDir == null ? null : Path.Combine(dataDir, "library.json");
            if (file == null || !File.Exists(file)) return empty;
            var info = new FileInfo(file);
            var stamp = file + "|" + info.Length + "|" + info.LastWriteTimeUtc.Ticks;
            lock (LibraryGate)
            {
                if (stamp == _libraryStamp) return _library;
                var installs = new Dictionary<string, KeyValuePair<string, string>>(StringComparer.Ordinal);
                var parsed = JsonObject(file, 64 * 1024 * 1024);
                foreach (var p in (parsed?["installed"] as JObject)?.Properties().Take(2000) ?? Enumerable.Empty<JProperty>())
                {
                    var path = (p.Value as JObject)?["path"]?.Type == JTokenType.String ? ((string)p.Value["path"]).Trim() : "";
                    if (path.Length > 0) installs[p.Name] = new KeyValuePair<string, string>(path, ((string)p.Value["name"] ?? "").Trim());
                }
                _libraryStamp = stamp; _library = installs;
                return installs;
            }
        }

        private static string SafeGameId(string game) => Regex.Replace(game ?? "", "[^A-Za-z0-9._-]", "");

        // The list the launcher would use (ach.rs list_for): a developer's first, then the website's copy.
        internal static string RecompLauncherList(string dataDir, string game)
        {
            var safe = SafeGameId(game);
            if (safe.Length == 0 || safe != game) return null;
            foreach (var folder in new[] { "dev-lists", "lists" })
            {
                var file = Path.Combine(dataDir, "achievements", folder, safe + ".json");
                var list = JsonObject(file, 4 * 1024 * 1024);
                if (list != null && (list["achievements"] is JArray || (string)list["source"] == "native")) return file;
            }
            return null;
        }

        // The launcher game id an install folder stands for: its library.json record, a copy the player
        // added (store.alias), or one game of a recomp holding several ("<recomp>--<game>").
        internal static NativeCollectionEntry RecompLauncherGame(string root, string selected, string gameName)
        {
            var dataDir = RecompLauncherData;
            if (dataDir == null || string.IsNullOrWhiteSpace(root)) return null;
            var full = Path.GetFullPath(root).TrimEnd('\\', '/');
            var installed = RecompLibrary(dataDir).Where(p => { try { return Path.GetFullPath(p.Value.Key).TrimEnd('\\', '/').Equals(full, StringComparison.OrdinalIgnoreCase); } catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException || ex is PathTooLongException) { return false; } }).ToList();
            if (installed.Count == 0) return null;
            var store = JsonObject(Path.Combine(dataDir, "achievements", "store.json"), MaxStoreBytes) ?? new JObject();
            var native = store["native"] as JObject ?? new JObject();
            var alias = store["alias"] as JObject ?? new JObject();
            var candidates = new List<NativeCollectionEntry>();
            foreach (var install in installed)
            {
                var manifest = JsonObject(Path.Combine(root, "recomplauncher.json"), 8 * 1024 * 1024);
                var subGames = (manifest?["games"] as JArray ?? new JArray()).OfType<JObject>().Where(g => g["id"]?.Type == JTokenType.String).ToList();
                if (subGames.Count > 0)
                    candidates.AddRange(subGames.Select(g => new NativeCollectionEntry { Id = install.Key + "--" + (string)g["id"], Name = ((string)g["name"] ?? (string)g["id"]).Trim() }));
                var listing = alias[install.Key]?.Type == JTokenType.String ? (string)alias[install.Key] : null;
                candidates.Add(new NativeCollectionEntry { Id = listing ?? install.Key, Name = install.Value.Value.Length > 0 ? install.Value.Value : install.Key });
                if (listing != null) candidates.Add(new NativeCollectionEntry { Id = install.Key, Name = install.Value.Value });
            }
            var known = candidates.Where(c => SafeGameId(c.Id) == c.Id && (RecompLauncherList(dataDir, c.Id) != null || native[c.Id] is JArray))
                .GroupBy(c => c.Id).Select(g => g.First()).ToList();
            foreach (var c in known) { c.UserBase = dataDir; c.GameDir = root; }
            if (!string.IsNullOrWhiteSpace(selected))
            {
                var exact = known.FirstOrDefault(c => c.Id.Equals(selected, StringComparison.OrdinalIgnoreCase) || c.Id.EndsWith("--" + selected, StringComparison.OrdinalIgnoreCase));
                if (exact != null) return exact;
            }
            if (known.Count <= 1) return known.FirstOrDefault();
            var listed = known.Where(c => c.Id.Contains("--")).ToList();
            return PickCollectionGame(listed.Count > 0 ? listed : known, null, gameName, "RecompLauncher install");
        }

        // The achievements as the launcher shows them (ach.rs effective): a list's empty titles come
        // from the names the game's runtime sent (store.native), and with no list those names are the list.
        internal static List<NativeAchievement> RecompLauncherSchema(string dataDir, string game, string listFile)
        {
            var store = JsonObject(Path.Combine(dataDir, "achievements", "store.json"), MaxStoreBytes) ?? new JObject();
            var names = ((store["native"] as JObject)?[game] as JArray ?? new JArray()).OfType<JObject>().ToList();
            var own = ((listFile != null ? JsonObject(listFile, 4 * 1024 * 1024) : null)?["achievements"] as JArray ?? new JArray()).OfType<JObject>().ToList();
            var rows = own.Count > 0 ? own : names;
            var entries = new List<NativeAchievement>();
            foreach (var row in rows.Take(2000))
            {
                var id = RecompNumber(row["id"]);
                if (id == null || entries.Any(e => e.Id == id.Value.ToString(CultureInfo.InvariantCulture))) continue;
                var nativeId = RecompNumber(row["native"]) ?? id;
                var name = own.Count > 0 ? names.FirstOrDefault(n => RecompNumber(n["id"]) == nativeId) : null;
                string Field(JObject o, string key) => o?[key]?.Type == JTokenType.String ? ((string)o[key]).Trim() : "";
                var title = Field(row, "title"); if (title.Length == 0) title = Field(name, "title");
                var description = Field(row, "description"); if (description.Length == 0) description = Field(name, "description");
                entries.Add(new NativeAchievement { Id = id.Value.ToString(CultureInfo.InvariantCulture), Name = title.Length > 0 ? title : "Achievement " + id, Description = description,
                    Points = (int?)RecompNumber(row["gamerscore"] ?? row["points"]) });
            }
            return entries;
        }

        // The launcher's number reading (ach.rs num): an integer, a float or a numeric string.
        private static long? RecompNumber(JToken token)
        {
            if (token == null) return null;
            double value;
            if (token.Type == JTokenType.Integer || token.Type == JTokenType.Float) value = (double)token;
            else if (token.Type != JTokenType.String || !double.TryParse(((string)token).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value)) return null;
            return value >= 0 && value < long.MaxValue && !double.IsNaN(value) ? (long?)Math.Floor(value) : null;
        }

        // One game's unlocks on this PC (a maker's test unlocks left out), the earliest kept, plus the
        // account's unlocks the launcher last fetched (store.mine).
        internal static Dictionary<string, DateTime?> RecompLauncherUnlocks(JObject store, string game)
        {
            var found = new Dictionary<string, DateTime?>(StringComparer.Ordinal);
            foreach (var unlock in (store["unlocks"] as JArray ?? new JArray()).OfType<JObject>())
            {
                if ((string)unlock["game"] != game || unlock["test"]?.Type == JTokenType.Boolean && (bool)unlock["test"]) continue;
                var id = RecompNumber(unlock["id"]);
                if (id == null) continue;
                var at = RecompNumber(unlock["at"]);
                var time = at.HasValue ? Unix(at.Value.ToString(CultureInfo.InvariantCulture)) : null;
                var key = id.Value.ToString(CultureInfo.InvariantCulture);
                if (!found.TryGetValue(key, out var known) || (time.HasValue && (!known.HasValue || time < known))) found[key] = time ?? known;
            }
            foreach (var row in ((store["mine"] as JObject)?[game]?["unlocks"] as JArray) ?? new JArray())
            {
                var id = row is JObject o ? RecompNumber(o["id"]) : RecompNumber(row);
                if (id == null) continue;
                var key = id.Value.ToString(CultureInfo.InvariantCulture);
                var at = row is JObject withTime ? RecompNumber(withTime["at"]) : null;
                if (!found.ContainsKey(key)) found[key] = at.HasValue ? Unix(at.Value.ToString(CultureInfo.InvariantCulture)) : null;
            }
            return found;
        }

        internal static JObject RecompLauncherStore(string file) =>
            JToken.Parse(Encoding.UTF8.GetString(Bytes(file, MaxStoreBytes)).TrimStart('﻿')) as JObject ?? throw new InvalidDataException("store.json is not an object.");

        // An install RecompLauncher's library.json records, with a list or names for one of its games.
        internal static bool IsRecompLauncherInstall(string root)
        {
            try { return RecompLauncherGame(root, null, null) != null; }
            catch (InvalidDataException) { return true; } // several games: the source is right, the choice is the user's
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException) { return false; }
        }

        // ---- Shared by the sources above ----

        // The first existing file of several the source merges (the first candidate when none exists yet), the others as extras.
        private static IEnumerable<string> FirstAndExtra(NativeSourceResult r, IEnumerable<string> candidates)
        {
            var all = candidates.ToList();
            var existing = all.Where(File.Exists).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            r.ExtraSaves = existing.Skip(1).ToList();
            return existing.Count > 0 ? existing.Take(1) : all.Take(1);
        }

        // Earned in any file, at the earliest known time.
        private static void Merge(Dictionary<string, DateTime?> into, Dictionary<string, DateTime?> unlocks)
        {
            foreach (var pair in unlocks)
                if (!into.TryGetValue(pair.Key, out var known) || (pair.Value.HasValue && (!known.HasValue || pair.Value < known))) into[pair.Key] = pair.Value ?? known;
        }

        private static void ApplyUnlocks(NativeSourceResult r, Dictionary<string, DateTime?> unlocked)
        {
            foreach (var a in r.Achievements)
            {
                a.Unlocked = unlocked.TryGetValue(a.Id, out var time);
                a.Time = a.Unlocked ? time : null;
            }
        }

        // EVAC: the PS4 game's trophy set and every profile's unlocks.bin, or the Xbox 360 game's
        // per-profile ReXGlue lists (definitions from dbox.tools by its title).
        private static void ResolveEvac(NativeSourceResult r, NativeSourceConfiguration c, NativeSourceReadContext context, out IEnumerable<string> saves, out IEnumerable<string> schemas)
        {
            var game = PickCollectionGame(EvacGames(r.Root), c.CollectionGame, context?.GameName, "EVAC collection");
            r.CollectionId = game.Id; r.TitleId = game.TitleId; r.Port = "evac-" + game.Backend;
            if (game.Backend == "ps4")
            {
                var set = DefaultTrophySet(game.GameDir) ?? throw new InvalidDataException("No trophy list (sce_sys/trophy/trophy00.trp) in " + game.GameDir + ".");
                schemas = new[] { set };
                saves = FirstAndExtra(r, EvacPs4UnlockFiles(game, int.Parse(Path.GetFileNameWithoutExtension(set).Substring(6), CultureInfo.InvariantCulture)));
                return;
            }
            r.X360Format = "toml";
            schemas = new string[0];
            saves = FirstAndExtra(r, EvacX360ProfileFiles(game));
        }

        // COGBox: one Gears game's profile lists (user, user-p<N>), its exported catalogue as definitions.
        private static void ResolveCogbox(NativeSourceResult r, NativeSourceConfiguration c, NativeSourceReadContext context, out IEnumerable<string> saves, out IEnumerable<string> schemas)
        {
            var location = CogboxLocation(r.Root) ?? throw new InvalidDataException("No CogBox.exe in this folder or the one above it.");
            var game = PickCollectionGame(CogboxEntries(location[0], location[1]), c.CollectionGame, context?.GameName, "COGBox collection");
            r.CollectionId = game.Id; r.TitleId = game.TitleId; r.X360Format = "toml";
            var catalog = CogboxCatalogFile(location[0], game.TitleId);
            schemas = File.Exists(catalog) ? new[] { catalog } : new string[0];
            saves = FirstAndExtra(r, CogboxProfileFiles(game.GameDir, game.TitleId));
        }
    }
}
