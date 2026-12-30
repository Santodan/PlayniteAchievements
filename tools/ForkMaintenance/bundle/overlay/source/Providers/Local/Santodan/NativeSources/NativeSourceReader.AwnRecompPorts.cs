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
    // One trophy set of a PS3 port: its definition file (Entry names it inside a disc image) and unlock file.
    internal sealed class Ps3PortSet
    {
        public string Set, File, Entry, Save;
    }

    // Ports added by Achievement Watcher Next after 3.13.1 (app/parser): Savage Wind, SuperNova 1 and 2,
    // Nebula, the PS3 ports with text unlocks (God of War Collection PC, Killzone 2 K2XPC), The Order:
    // 1886 and the other recorders of Grand Theft Auto VI. Files are only read, never run or written.
    internal static partial class NativeSourceReader
    {
        // ---- Savage Wind, SuperNova, Nebula (AWN recompPortTable.js, recompPortFormats.js) ----

        internal static bool IsTextPort(string source) => source == "savagewind" || source == "supernova1" || source == "supernova2" || source == "nebula";

        // Nebula's program name is also used by unrelated programs: one of its own files must sit beside it.
        internal static bool IsNebula(string root, IEnumerable<string> executables) =>
            executables.Any(e => Regex.IsMatch(e, @"^Nebula(?:Vk|D11)?(?:-x86-64-v2)?$", RegexOptions.IgnoreCase)) &&
            (Directory.Exists(Path.Combine(root, "versions")) || File.Exists(Path.Combine(root, "smg_game.dll")) || File.Exists(Path.Combine(root, "nebula-files.txt")));

        // A copy with portable.txt (the exe's folder, or two above it for an installed version) keeps its data beside it.
        internal static string NebulaSave(string root)
        {
            var portable = new[] { root, Path.GetFullPath(Path.Combine(root, "..", "..")) }.FirstOrDefault(f => File.Exists(Path.Combine(f, "portable.txt")));
            return portable != null ? Path.Combine(portable, "data", "achievements.ini") : Path.Combine(Local, "Nebula", "achievements.ini");
        }

        internal static Dictionary<string, DateTime?> ParseTextPort(string source, string text)
        {
            var unlocks = new Dictionary<string, DateTime?>(StringComparer.Ordinal);
            text = text ?? "";
            if (source == "savagewind")
            {
                if (!text.StartsWith("# Savage Wind achievements", StringComparison.Ordinal) || !text.EndsWith("\n", StringComparison.Ordinal))
                    throw new InvalidDataException("Not a Savage Wind achievement file, or the last line is cut; retry after the game saves.");
                foreach (var line in text.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Length > 0 && "#@!".IndexOf(l[0]) < 0))
                {
                    var row = Regex.Match(line, @"^([A-Za-z0-9_]+)\t(\d{1,12})$");
                    if (!row.Success) throw new InvalidDataException("Not an \"<id> <time>\" line.");
                    // The same achievement in several saves keeps its earliest known time.
                    Merge(unlocks, new Dictionary<string, DateTime?> { [row.Groups[1].Value] = Unix(row.Groups[2].Value) });
                }
                return unlocks;
            }
            if (source == "nebula")
            {
                if (!text.StartsWith("# generation ", StringComparison.Ordinal) || !text.EndsWith("\n", StringComparison.Ordinal))
                    throw new InvalidDataException("Not a Nebula achievement file, or the last line is cut; retry after the game saves.");
                foreach (var line in text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && l[0] != '#' && l != "[kept]"))
                {
                    var at = line.IndexOf('=');
                    if (at < 1) throw new InvalidDataException("Not an \"<id>=<date>\" line.");
                    var id = line.Substring(0, at).Trim();
                    if (!unlocks.ContainsKey(id)) unlocks[id] = IsoTime(line.Substring(at + 1).Trim());
                }
                return unlocks;
            }
            // SuperNova: a last line without its newline is still being written.
            var lines = text.Split('\n').ToList();
            lines.RemoveAt(lines.Count - 1);
            if (lines.Count == 0) throw new InvalidDataException("No complete line yet; retry after the game saves.");
            foreach (var line in lines.Select(l => l.TrimEnd('\r')).Where(l => l.Trim().Length > 0 && !l.TrimStart().StartsWith("#", StringComparison.Ordinal)))
            {
                var row = Regex.Match(line, @"^\s*([\w.-]{1,95})\s+(\d{1,12})\s*$");
                if (!row.Success) throw new InvalidDataException("Not an \"<id> <time>\" line.");
                if (!unlocks.ContainsKey(row.Groups[1].Value)) unlocks[row.Groups[1].Value] = Unix(row.Groups[2].Value);
            }
            return unlocks;
        }

        private static DateTime? IsoTime(string value) =>
            Regex.IsMatch(value, @"^\d{4}-\d{2}-\d{2}T") && DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var date) &&
            date.Year >= 2000 && date.Year <= 2100 ? date.UtcDateTime : (DateTime?)null;

        // Every save file of the result, read and merged.
        private static void ReadMerged(NativeSourceResult r, Func<string, Dictionary<string, DateTime?>> read)
        {
            var unlocks = new Dictionary<string, DateTime?>(StringComparer.Ordinal);
            foreach (var file in new[] { r.Save }.Concat(r.ExtraSaves).Where(File.Exists).Distinct(StringComparer.OrdinalIgnoreCase)) Merge(unlocks, read(file));
            ApplyUnlocks(r, unlocks);
        }

        // ---- PS3 ports with text unlocks (AWN ps3Recomp.js, ps3RecompLauncher.js) ----

        // "<id> [<unix seconds>] [<name>]" lines under a "#" title, rewritten whole: a cut file is being written.
        internal static Dictionary<string, DateTime?> ParsePs3Text(string text)
        {
            if (string.IsNullOrEmpty(text) || !text.EndsWith("\n", StringComparison.Ordinal)) throw new InvalidDataException("The trophy file is being written; retry after the game saves.");
            var unlocks = new Dictionary<string, DateTime?>(StringComparer.Ordinal);
            foreach (var line in text.Split('\n').Select(l => l.TrimEnd('\r')))
            {
                var row = Regex.Match(line, @"^(\d{1,4})(?:[ \t]+(\d{1,12}))?(?:[ \t]|$)");
                if (!row.Success) continue;
                var id = int.Parse(row.Groups[1].Value, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture);
                if (!unlocks.ContainsKey(id)) unlocks[id] = Unix(row.Groups[2].Value);
            }
            return unlocks;
        }

        // <port>\userdata\trophies\<set>.txt, or userdata\dev_hdd0\home\<user>\trophy\<set>.txt; a set found twice keeps the first.
        internal static List<string> Ps3UserdataFiles(string root)
        {
            var userdata = Path.Combine(root, "userdata");
            if (!Directory.Exists(userdata)) return new List<string>();
            return new[] { Path.Combine(userdata, "trophies") }
                .Concat(Subfolders(Path.Combine(userdata, "dev_hdd0", "home")).Where(d => Regex.IsMatch(Path.GetFileName(d), @"^\d+$")).Select(d => Path.Combine(d, "trophy")))
                .SelectMany(d => Files(d, "NPWR*.txt", 0)).Where(f => Regex.IsMatch(Path.GetFileName(f), @"^NPWR\d{5}_\d{2}\.txt$", RegexOptions.IgnoreCase))
                .GroupBy(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase).Select(g => g.First()).ToList();
        }

        // Sets a runtime installs the way a console does (RACiT): data\dev_hdd0\home\<user>\trophy\<set>, unlocks
        // in trophies.txt. One holding TROPUSR.DAT is RPCS3's and is left to its provider.
        internal static List<Ps3PortSet> Ps3InstalledSets(string root) =>
            Subfolders(Path.Combine(root, "data", "dev_hdd0", "home")).Where(d => Regex.IsMatch(Path.GetFileName(d), @"^\d+$"))
                .SelectMany(d => Subfolders(Path.Combine(d, "trophy")))
                .Where(d => Regex.IsMatch(Path.GetFileName(d), @"^NPWR\d{5}_\d{2}$") && File.Exists(Path.Combine(d, "TROPCONF.SFM")) &&
                    File.Exists(Path.Combine(d, "TROP.SFM")) && !File.Exists(Path.Combine(d, "TROPUSR.DAT")))
                .Select(d => new Ps3PortSet { Set = Path.GetFileName(d), File = Path.Combine(d, "TROP.SFM"), Save = Path.Combine(d, "trophies.txt") }).ToList();

        internal static bool IsPs3TextPort(string root) => File.Exists(Path.Combine(root, "k2xpc.cfg")) || Ps3UserdataFiles(root).Count > 0 || Ps3InstalledSets(root).Count > 0;

        private static string SmallText(string file)
        {
            try { return File.Exists(file) && new FileInfo(file).Length <= 256 * 1024 ? Text(file) : ""; }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { return ""; }
        }

        // A path a port's settings name, as the port would open it; null when it is not one.
        private static string PortPath(string root, string value)
        {
            var text = (value ?? "").Trim().Trim('"').Trim();
            if (text.Length == 0 || text.IndexOfAny(Path.GetInvalidPathChars()) >= 0) return null;
            try { return Path.GetFullPath(Path.Combine(root, text)); }
            catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException || ex is PathTooLongException) { return null; }
        }

        // The trophy sets of the disc copy at `place` (a decrypted .iso, a PS3_GAME folder or the one holding it); null when it is none.
        private static List<Ps3PortSet> Ps3DiscSets(string place)
        {
            if (place.EndsWith(".iso", StringComparison.OrdinalIgnoreCase) && File.Exists(place))
                return NativeIsoReader.Folders(place, "PS3_GAME/TROPDIR").Where(n => Regex.IsMatch(n, @"^NPWR\d{5}_\d{2}$"))
                    .Select(n => new Ps3PortSet { Set = n, File = place, Entry = "PS3_GAME/TROPDIR/" + n + "/TROPHY.TRP" }).ToList();
            var game = new[] { place, Path.Combine(place, "PS3_GAME") }.FirstOrDefault(d => File.Exists(Path.Combine(d, "PARAM.SFO")) && Directory.Exists(Path.Combine(d, "TROPDIR")));
            return game == null ? null : Subfolders(Path.Combine(game, "TROPDIR")).Where(d => Regex.IsMatch(Path.GetFileName(d), @"^NPWR\d{5}_\d{2}$") && File.Exists(Path.Combine(d, "TROPHY.TRP")))
                .Select(d => new Ps3PortSet { Set = Path.GetFileName(d), File = Path.Combine(d, "TROPHY.TRP") }).ToList();
        }

        // The disc copies the port may play: those its .ini files name (disc=, game=), else any at most four folders
        // below the port or below the scan_folder / game_folder lines of k2xpc.cfg.
        private static IEnumerable<List<Ps3PortSet>> Ps3Discs(string root)
        {
            var named = Files(root, "*.ini", 0).Take(16)
                .SelectMany(f => Regex.Matches(SmallText(f), @"(?im)^[ \t]*(?:disc|game)[ \t]*=[ \t]*(.+?)[ \t]*\r?$").Cast<Match>())
                .Select(m => PortPath(root, m.Groups[1].Value)).Where(p => p != null).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (named.Count > 0) return named.Select(Ps3DiscSets).Where(s => s != null).ToList();
            var starts = new[] { root }.Concat(Regex.Matches(SmallText(Path.Combine(root, "k2xpc.cfg")), @"(?m)^[ \t]*(?:scan_folder|game_folder)[ \t]+(.+?)[ \t]*\r?$").Cast<Match>()
                .Select(m => PortPath(root, m.Groups[1].Value)).Where(p => p != null));
            return starts.Distinct(StringComparer.OrdinalIgnoreCase).SelectMany(Ps3DiscsBelow);
        }

        private static IEnumerable<List<Ps3PortSet>> Ps3DiscsBelow(string start)
        {
            var queue = new Queue<KeyValuePair<string, int>>();
            queue.Enqueue(new KeyValuePair<string, int>(start, 0));
            for (var visited = 0; queue.Count > 0 && visited < 200; visited++)
            {
                var current = queue.Dequeue();
                var disc = Ps3DiscSets(current.Key);
                if (disc != null) { yield return disc; continue; }
                foreach (var image in Files(current.Key, "*.iso", 0)) yield return Ps3DiscSets(image) ?? new List<Ps3PortSet>();
                if (current.Value >= 4) continue;
                foreach (var child in Subfolders(current.Key))
                    if (!Regex.IsMatch(Path.GetFileName(child), @"^(?:\.git|node_modules|ps3recomp|gamedata|shadercache|build|installer|userdata|toolchain|sdk|tools)$", RegexOptions.IgnoreCase))
                        queue.Enqueue(new KeyValuePair<string, int>(child, current.Value + 1));
            }
        }

        // The game's name in a trophy set (<title-name>); its documents come first in the package.
        private static string Ps3SetTitle(Ps3PortSet set)
        {
            try
            {
                byte[] head;
                if (set.Entry != null) head = NativeIsoReader.Read(set.File, set.Entry, 128 * 1024 * 1024) ?? new byte[0];
                else
                    using (var stream = new FileStream(set.File, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    {
                        head = new byte[(int)Math.Min(1024 * 1024, stream.Length)];
                        int count = 0, read;
                        while (count < head.Length && (read = stream.Read(head, count, head.Length - count)) > 0) count += read;
                    }
                var title = Regex.Match(Encoding.UTF8.GetString(head, 0, Math.Min(head.Length, 1024 * 1024)), "<title-name>([^<]{1,200})</title-name>");
                return title.Success ? System.Net.WebUtility.HtmlDecode(title.Groups[1].Value).Trim() : set.Set;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { return set.Set; }
        }

        // A port keeping its unlocks as text: the set of the Playnite game (one port can hold several games) and
        // its own unlock file. False when the folder is no such port, or its definitions are configured by hand.
        private static bool ResolvePs3Text(NativeSourceResult r, NativeSourceConfiguration c, NativeSourceReadContext context, out IEnumerable<string> saves, out IEnumerable<string> schemas)
        {
            var files = Ps3UserdataFiles(r.Root);
            var installed = Ps3InstalledSets(r.Root);
            saves = files.Concat(installed.Select(s => s.Save)).ToList();
            schemas = new string[0];
            if (files.Count == 0 && installed.Count == 0) return false;
            if (!string.IsNullOrWhiteSpace(c.SchemaPath) || !string.IsNullOrWhiteSpace(context?.Locations.DefinitionFolders)) return true;
            var sets = installed;
            if (files.Count > 0)
            {
                var byName = files.ToDictionary(f => Path.GetFileNameWithoutExtension(f), StringComparer.OrdinalIgnoreCase);
                sets = Ps3Discs(r.Root).FirstOrDefault(d => d.Any(s => byName.ContainsKey(s.Set))) ??
                    throw new InvalidDataException("This port saved trophies, but no disc copy (folder or decrypted .iso) holding the set " + string.Join(", ", byName.Keys) + " was found. Select its TROPHY.TRP as the definition file.");
                foreach (var set in sets) set.Save = byName.TryGetValue(set.Set, out var own) ? own : Path.Combine(Path.GetDirectoryName(files[0]), set.Set + ".txt");
            }
            var game = sets.Count == 1 ? sets[0] : null;
            if (game == null)
            {
                var picked = PickCollectionGame(sets.Select(s => new NativeCollectionEntry { Id = s.Set, Name = Ps3SetTitle(s) }).ToList(), c.CollectionGame, context?.GameName, "PS3 port");
                r.CollectionId = picked.Id;
                game = sets.First(s => s.Set == picked.Id);
            }
            r.SchemaEntry = game.Entry;
            saves = new[] { game.Save };
            schemas = new[] { game.File };
            return true;
        }

        // The TROPHY.TRP inside a disc image, copied to this game's cache folder where the trophy reader opens it.
        private static List<NativeAchievement> Ps3IsoSchema(NativeSourceResult r, string cache)
        {
            var set = Regex.Match((r.SchemaEntry ?? "") + "|" + Path.GetFileName(r.Save ?? ""), @"NPWR\d{5}_\d{2}", RegexOptions.IgnoreCase).Value.ToUpperInvariant();
            if (set.Length == 0) throw new InvalidDataException("No trophy set is known for this disc image. Select its TROPHY.TRP as the definition file.");
            var bytes = NativeIsoReader.Read(r.Schema, "PS3_GAME/TROPDIR/" + set + "/TROPHY.TRP", 128 * 1024 * 1024) ??
                throw new InvalidDataException("The disc image holds no readable trophy set " + set + "; it must be a decrypted .iso.");
            var folder = Path.Combine(string.IsNullOrWhiteSpace(cache) ? Path.Combine(Path.GetTempPath(), "PlayniteAchievements") : cache, "ps3iso", set);
            var target = Path.Combine(folder, "TROPHY.TRP");
            Directory.CreateDirectory(folder);
            if (!File.Exists(target) || new FileInfo(target).Length != bytes.Length || !File.ReadAllBytes(target).SequenceEqual(bytes)) File.WriteAllBytes(target, bytes);
            return NativeTrophyReader.Read(target, cache);
        }

        // ---- The Order: 1886 (PS4 port, AWN ps4RecompProgress.js parseSealed, ps4RecompConfig.js profileDir) ----

        private static readonly string[] Ps4GameKeys = { "game_dir", "game_path", "game", "app0", "prepared_dir", "base_dir", "base", "update" };

        // user\<profile>, when one folder there keeps a settings.json naming the game, with that game's dump: { profile, dump }.
        private static string[] SealedProfile(string root)
        {
            var found = new List<string[]>();
            foreach (var dir in Subfolders(Path.Combine(root, "user")))
            {
                var values = JsonObject(Path.Combine(dir, "settings.json"), 256 * 1024);
                if (values == null) continue;
                var groups = new[] { values }.Concat(values.Properties().Where(p => Regex.IsMatch(p.Name, "^(?:launcher|paths|folders)$", RegexOptions.IgnoreCase)).Select(p => p.Value).OfType<JObject>()).ToList();
                var named = Ps4GameKeys.SelectMany(k => groups.Select(g => g[k])).Where(t => t?.Type == JTokenType.String).Select(t => (string)t).ToList();
                if (named.Count == 0) continue;
                var dump = named.SelectMany(v => new[] { PortPath(root, v), PortPath(dir, v) }).FirstOrDefault(p => p != null && File.Exists(Path.Combine(p, "sce_sys", "param.sfo")));
                found.Add(new[] { dir, dump });
            }
            return found.Count == 1 ? found[0] : null;
        }

        // <user>\trophies\<CUSA>\<NPWR set>\user-<N>\unlocks.txt, one file per edition of the game.
        private static List<string> SealedFiles(string user) =>
            Subfolders(Path.Combine(user, "trophies")).Where(d => Regex.IsMatch(Path.GetFileName(d), @"^CUSA\d{5}$", RegexOptions.IgnoreCase))
                .SelectMany(Subfolders).Where(d => Regex.IsMatch(Path.GetFileName(d), @"^NPWR\d{5}_\d{2}$"))
                .SelectMany(Subfolders).Where(d => Regex.IsMatch(Path.GetFileName(d), @"^user-\d{1,10}$", RegexOptions.IgnoreCase))
                .Select(d => Path.Combine(d, "unlocks.txt")).Where(File.Exists).ToList();

        internal static bool IsSealedPs4(string root)
        {
            var user = Path.Combine(root, "user");
            if (!Directory.Exists(user)) return false;
            return SealedFiles(user).Count > 0 || Subfolders(user).Any(d => SealedFiles(d).Count > 0) || SealedProfile(root)?[1] != null;
        }

        private static void ResolveSealedPs4(NativeSourceResult r, out IEnumerable<string> saves, out IEnumerable<string> schemas)
        {
            r.Port = "ps4-sealed";
            var user = Path.Combine(r.Root, "user");
            var profile = SealedProfile(r.Root);
            var dump = profile?[1];
            var set = DefaultTrophySet(dump);
            schemas = set != null ? new[] { set } : new string[0];
            var files = (profile != null ? SealedFiles(profile[0]) : new List<string>()).Concat(SealedFiles(user)).ToList();
            if (files.Count == 0) files = Subfolders(user).SelectMany(SealedFiles).ToList();
            string Folder(string file, int up) { for (; up > 0; up--) file = Path.GetDirectoryName(file); return Path.GetFileName(file); }
            // Every edition's file of one trophy list is merged; another list belongs to another game.
            var lists = files.Select(f => Folder(f, 2)).Distinct().ToList();
            if (lists.Count > 1)
            {
                var bind = dump == null ? null : Path.Combine(dump, "sce_sys", "npbind.dat");
                var own = bind != null && File.Exists(bind) ? Regex.Match(Encoding.ASCII.GetString(Bytes(bind, 1024 * 1024)), @"NPWR\d{5}_\d{2}").Value : "";
                var title = dump == null ? null : SfoTitleId(Path.Combine(dump, "sce_sys", "param.sfo"));
                files = own.Length > 0 ? files.Where(f => Folder(f, 2) == own).ToList() : files.Where(f => Folder(f, 3).Equals(title, StringComparison.OrdinalIgnoreCase)).ToList();
            }
            saves = FirstAndExtra(r, files);
        }

        // "<TAG>-TROPHIES 1 <title> <set> <n>", "<id> <unix time>" rows, then "END <rows> <FNV-1a 64 of all before it>".
        internal static Dictionary<string, DateTime?> ParseSealed(byte[] body)
        {
            var text = Encoding.GetEncoding("ISO-8859-1").GetString(body ?? new byte[0]);
            var end = text.LastIndexOf("END ", StringComparison.Ordinal);
            var lines = text.Substring(0, Math.Max(end, 0)).Split('\n');
            if (end >= 0 && !Regex.IsMatch(lines[0], @"^[A-Z0-9]{2,16}-TROPHIES 1 CUSA\d{5} NPWR\d{5}_\d{2} \d{1,4}$")) throw new InvalidDataException("Not a sealed PS4 trophy file.");
            var seal = Regex.Match(end < 0 ? "" : text.Substring(end).TrimEnd(), @"^END (\d{1,4}) ([0-9a-fA-F]{1,16})$");
            var rows = lines.Skip(1).Take(Math.Max(0, lines.Length - 2)).Select(l => Regex.Match(l, @"^(\d{1,4}) (\d{1,19})$")).ToList();
            var hash = 0xcbf29ce484222325UL;
            for (var i = 0; i < end; i++) hash = unchecked((hash ^ body[i]) * 0x100000001b3UL);
            if (!seal.Success || rows.Any(m => !m.Success) || int.Parse(seal.Groups[1].Value, CultureInfo.InvariantCulture) != rows.Count ||
                ulong.Parse(seal.Groups[2].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture) != hash)
                throw new InvalidDataException("The trophy file's seal does not match: it is being written or damaged. Retry after the game saves.");
            var unlocks = new Dictionary<string, DateTime?>(StringComparer.Ordinal);
            foreach (var row in rows)
                Merge(unlocks, new Dictionary<string, DateTime?> { [int.Parse(row.Groups[1].Value, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture)] = UnixOrMilliseconds(row.Groups[2].Value) });
            return unlocks;
        }

        // ---- Grand Theft Auto VI: the runtimes and the recorders other than Meritline (AWN gta6Runners.js, meritline.js) ----

        // Data folders a runtime uses outside its own, under LOCALAPPDATA and APPDATA.
        private static readonly string[] Gta6LocalData = { @"larp\data", @"bogdy\data", @"JustCity\data", @"vodka\data", "victory", @"clancy\data", @"jaxe\data", @"darner\data" };
        private static readonly string[] Gta6LauncherApps = { "app.vglalala.vodka-rdna", "app.kovak", "app.skuza.vodka", "app.tequila.launcher" };
        private static readonly string[] Gta6DataVariables = { "LARP_DATA_DIR", "KOVAK_DATA_DIR", "DARNER_DATA_DIR", "VICTORY_DATA_DIR", "BOGDY_DATA_DIR", "JAXE_DATA_DIR", "CLANCY_DATA_DIR", "LEONIDA_DATA_DIR" };

        // A LARP-family runtime by its replacement shaders (shader-replace\<16 hex>.<stage>.dxil), beside its program or in bin.
        internal static bool IsGta6Runtime(string root) => new[] { root, Path.Combine(root, "bin") }.Any(d => Files(Path.Combine(d, "shader-replace"), "*.dxil", 0)
            .Any(f => Regex.IsMatch(Path.GetFileName(f), @"^[0-9a-f]{16}\.(?:compute|pixel|vertex|mesh)\.dxil$", RegexOptions.IgnoreCase)));

        // The runtime's own folders: the install, its bin and native, and the package around them.
        private static List<string> Gta6Homes(string root)
        {
            if (string.IsNullOrWhiteSpace(root)) return new List<string>();
            var full = Path.GetFullPath(root).TrimEnd('\\', '/');
            var inside = Regex.IsMatch(Path.GetFileName(full), "^(?:bin|native)$", RegexOptions.IgnoreCase) ? Path.GetDirectoryName(full) : null;
            var package = inside ?? full;
            return new[] { full, package, Path.Combine(package, "bin"), Path.Combine(package, "native") }.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        // Every file a recorder may keep the unlocks in, missing ones included: Meritline's, its per-runtime
        // stores, the SumoNoir mod, Achievements Enhanced, LarpCity, Larp More Better, Tequila and Local Achievements.
        internal static List<string> Gta6RecordFiles(string root)
        {
            var files = new List<string>();
            if (string.IsNullOrWhiteSpace(Local)) return files;
            files.Add(Path.Combine(Local, "victory", "Achievements", "progress.txt"));
            var homes = Gta6Homes(root);
            var stems = homes.SelectMany(h => Files(h, "*.exe", 0)).Select(f => Path.GetFileNameWithoutExtension(f).ToLowerInvariant())
                .Where(s => Regex.IsMatch(s, "^[a-z0-9_-]{1,64}$") && !Regex.IsMatch(s, "launcher|setup|unins|^(?:larp|vodka|victory|game_scarlett_master)$"));
            files.AddRange(new[] { "darner" }.Concat(stems).Distinct().Select(s => Path.Combine(Local, s, "Achievements", "progress.txt")));

            var data = new List<string>();
            var mods = homes.Select(h => Path.Combine(h, "mods")).ToList();
            void Add(List<string> into, string from, string value)
            {
                var path = string.IsNullOrWhiteSpace(value) || Regex.IsMatch(value, "[%$]") ? null : PortPath(from, value);
                if (path != null) into.Add(path);
            }
            foreach (var home in homes)
            {
                data.Add(Path.Combine(home, "data"));
                // Settings beside the runtime: a portable VODKA-style launcher's, Larp More Better's.
                var paths = JsonObject(Path.Combine(home, "launcher-config.json"), 1024 * 1024)?["paths"] as JObject;
                Add(data, home, paths?["dataDir"]?.ToString());
                Add(mods, home, paths?["modsDir"]?.ToString());
                var overrides = Regex.Match(SmallText(Path.Combine(home, "lmb.toml")), @"(?ms)^[ \t]*\[overrides\][ \t]*(?:#[^\n]*)?\r?\n(.*?)(?=^[ \t]*\[|\z)").Groups[1].Value;
                string Toml(string name)
                {
                    var m = Regex.Match(overrides, @"(?m)^[ \t]*" + name + @"[ \t]*=[ \t]*(?:'([^']*)'|""((?:[^""\\]|\\.)*)"")");
                    return m.Groups[1].Success ? m.Groups[1].Value : Regex.Replace(m.Groups[2].Value, @"\\(.)", "$1");
                }
                Add(data, home, Toml("LARP_DATA_DIR"));
                Add(mods, home, Toml("LARP_MODS_DIR"));
            }
            foreach (var app in Gta6LauncherApps.Where(_ => !string.IsNullOrWhiteSpace(Roaming)))
            {
                var folder = Path.Combine(Roaming, app);
                data.Add(Path.Combine(folder, "data"));
                var paths = JsonObject(Path.Combine(folder, "launcher-config.json"), 1024 * 1024)?["paths"] as JObject;
                Add(data, folder, paths?["dataDir"]?.ToString());
                Add(mods, folder, paths?["modsDir"]?.ToString());
            }
            if (!string.IsNullOrWhiteSpace(Roaming)) data.Add(Path.Combine(Roaming, "GimzzyLarp", "data"));
            data.AddRange(Gta6LocalData.Select(d => Path.Combine(Local, d)));
            // AmericasLauncher's launch options, for any runner, when they name a whole path.
            var options = JsonObject(Path.Combine(Local, "AmericasLauncher", "launch-options.json"), 1024 * 1024);
            foreach (var runner in (options?["runners"] as JObject ?? options)?.Properties().Select(p => p.Value).OfType<JObject>() ?? Enumerable.Empty<JObject>())
                foreach (var variable in (runner["env"] as JObject ?? runner["Env"] as JObject)?.Properties() ?? Enumerable.Empty<JProperty>())
                {
                    var value = variable.Value.ToString().Trim().Trim('"');
                    if (!Regex.IsMatch(value, @"^[a-zA-Z]:[\\/]")) continue;
                    if (Gta6DataVariables.Contains(variable.Name.ToUpperInvariant())) Add(data, Local, value);
                    else if (variable.Name.Equals("LARP_MODS_DIR", StringComparison.OrdinalIgnoreCase)) Add(mods, Local, value);
                }
            // XSEmu keeps each runner's data in its own folder.
            ReadSectionIni(Path.Combine(Local, "XSEmu", "XSEmuLauncher", "settings.ini")).TryGetValue("runners.folder", out var chosen);
            foreach (var runners in new[] { PortPath(Local, (chosen ?? "").Replace(@"\\", @"\")), Path.Combine(Local, "XSEmu", "runners") }.Where(d => d != null))
                foreach (var home in Subfolders(runners).Where(d => File.Exists(Path.Combine(d, "runner.json"))).Take(64))
                {
                    data.Add(Path.Combine(home, "data"));
                    var adopted = JsonObject(Path.Combine(home, "adopted.json"), 1024 * 1024)?["home"]?.ToString();
                    if (!string.IsNullOrWhiteSpace(adopted)) Add(data, home, Path.Combine(adopted.Trim(), "data"));
                }

            foreach (var dir in data.Distinct(StringComparer.OrdinalIgnoreCase))
                files.AddRange(new[] { Path.Combine(dir, "achievements", "progress.txt"), Path.Combine(dir, "7952987A", "achievements.json"), Path.Combine(dir, "7952987A", "achievements.txt") });
            files.Add(Path.Combine(Local, "GTA VI Achievements Enhanced", "progress.txt"));
            files.Add(Path.Combine(Local, "larp", "achievements", "progress.txt"));
            foreach (var dir in mods.Distinct(StringComparer.OrdinalIgnoreCase).Where(d => File.Exists(Path.Combine(d, "local_achievements.dll"))))
                files.AddRange(new[] { Path.Combine(dir, "Local-interactives", "local_achievements.txt"), Path.Combine(dir, "local-achievements", "achievements.txt") });
            return files.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        // Each recorder keeps only what it saw: unlocked when any says so (a time, or 100% from one that keeps no
        // time), at the earliest time. A file of another program is skipped while one can be read.
        private static void ReadMeritline(NativeSourceResult r)
        {
            var merged = new Dictionary<int, KeyValuePair<int, long>>();
            Exception failure = null;
            var readable = false;
            foreach (var file in new[] { r.Save }.Concat(r.ExtraSaves).Where(File.Exists).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    foreach (var pair in ParseMeritline(Encoding.UTF8.GetString(Bytes(file, 8 * 1024 * 1024)), r.Achievements.Count))
                    {
                        var known = merged.TryGetValue(pair.Key, out var k) ? k : new KeyValuePair<int, long>(0, 0);
                        var time = known.Value == 0 ? pair.Value.Value : pair.Value.Value == 0 ? known.Value : Math.Min(known.Value, pair.Value.Value);
                        merged[pair.Key] = new KeyValuePair<int, long>(Math.Max(known.Key, pair.Value.Key), time);
                    }
                    readable = true;
                }
                catch (Exception ex) when (ex is IOException || ex is InvalidDataException || ex is UnauthorizedAccessException) { failure = ex; }
            }
            if (!readable) throw new InvalidDataException(failure?.Message ?? "No readable GTA VI progress file.");
            foreach (var a in r.Achievements)
            {
                if (!int.TryParse(a.Id, NumberStyles.None, CultureInfo.InvariantCulture, out var id) || !merged.TryGetValue(id, out var state)) continue;
                a.Unlocked = state.Value > 0 || state.Key >= 100;
                a.Time = a.Unlocked ? Unix(state.Value.ToString(CultureInfo.InvariantCulture)) : null;
                a.Progress = a.Goal > 0 ? Math.Min(state.Key, a.Goal.Value) : (int?)null;
            }
        }

        // The rows of a recorder's file as "<id> <percent> <time>" lines: an achievements.json (schema 1, entries by
        // id), the [[achievements.txt]] part of a file made of named parts, or the text itself.
        private static IEnumerable<string> Gta6Rows(string text)
        {
            if (text.TrimStart().StartsWith("{", StringComparison.Ordinal))
            {
                JObject saved;
                try { saved = JObject.Parse(text); }
                catch (Newtonsoft.Json.JsonException) { throw new InvalidDataException("The GTA VI progress file is being written or is not one."); }
                if (saved["schema"]?.ToString() != "1" || !(saved["entries"] is JObject entries)) throw new InvalidDataException("No GTA VI progress in this file.");
                long Whole(JToken t) => t != null && (t.Type == JTokenType.Integer || t.Type == JTokenType.Float) ? Math.Max(0, (long)(double)t) : 0;
                return new[] { "#" }.Concat(entries.Properties().Select(p => p.Name + " " + Whole((p.Value as JObject)?["percent"]) + " " + Whole((p.Value as JObject)?["unlocked_at"])));
            }
            var lines = text.Split('\n').Select(l => l.Trim()).ToList();
            bool Head(string l) => Regex.IsMatch(l, @"^\[\[.+\]\]$");
            if (!lines.Any(Head)) return lines;
            var start = lines.IndexOf("[[achievements.txt]]");
            if (start < 0) throw new InvalidDataException("No GTA VI progress in this file.");
            return new[] { "#" }.Concat(lines.Skip(start + 1).TakeWhile(l => !Head(l)));
        }
    }

    // The few small files a game is recognised by inside an ISO 9660 image (AWN util/iso9660.js): only the
    // needed sectors are read, names match without case or version, files split over extents are refused.
    internal static class NativeIsoReader
    {
        private const int Sector = 2048;

        private sealed class Record { public string Name; public long Extent, Length; public bool Directory, Split; }

        internal static List<string> Folders(string image, string inner) =>
            With(image, stream => { var dir = Find(stream, inner); return dir != null && dir.Directory ? Entries(stream, dir).Where(e => e.Directory).Select(e => e.Name).ToList() : null; }) ?? new List<string>();

        internal static byte[] Read(string image, string inner, int max) =>
            With(image, stream => { var file = Find(stream, inner); return file == null || file.Directory || file.Split || file.Length > max ? null : At(stream, file.Extent * Sector, (int)file.Length); });

        private static T With<T>(string image, Func<FileStream, T> read) where T : class
        {
            try
            {
                if (!File.Exists(image) || (File.GetAttributes(image) & FileAttributes.ReparsePoint) != 0) return null;
                using (var stream = new FileStream(image, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) return read(stream);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { return null; }
        }

        private static byte[] At(FileStream stream, long offset, int length)
        {
            if (offset < 0 || offset + length > stream.Length) return null;
            var buffer = new byte[length];
            stream.Position = offset;
            int count = 0, read;
            while (count < length && (read = stream.Read(buffer, count, length - count)) > 0) count += read;
            return count == length ? buffer : null;
        }

        private static Record Parse(byte[] b, int at, long size)
        {
            int length = b[at];
            if (length < 34 || at + length > b.Length || 33 + b[at + 32] > length) return null;
            var record = new Record { Extent = BitConverter.ToUInt32(b, at + 2), Length = BitConverter.ToUInt32(b, at + 10), Directory = (b[at + 25] & 0x02) != 0, Split = (b[at + 25] & 0x80) != 0 };
            if (record.Extent * Sector + record.Length > size) return null;
            record.Name = Regex.Replace(Regex.Replace(Encoding.ASCII.GetString(b, at + 33, b[at + 32]), @";\d+$", ""), @"\.$", "");
            return record;
        }

        private static List<Record> Entries(FileStream stream, Record directory)
        {
            var entries = new List<Record>();
            var body = directory.Length > 1024 * 1024 ? null : At(stream, directory.Extent * Sector, (int)directory.Length);
            for (var at = 0; body != null && at < body.Length && entries.Count < 4096;)
            {
                // A record never crosses a sector: a zero length pads to the next one.
                if (body[at] == 0) { at = (at / Sector + 1) * Sector; continue; }
                var record = Parse(body, at, stream.Length);
                if (record == null) break;
                if (record.Name != "\0" && record.Name != "\u0001") entries.Add(record);
                at += body[at];
            }
            return entries;
        }

        private static Record Find(FileStream stream, string inner)
        {
            Record current = null;
            for (var i = 0; i < 32 && current == null; i++)
            {
                var descriptor = At(stream, (16L + i) * Sector, Sector);
                if (descriptor == null || Encoding.ASCII.GetString(descriptor, 1, 5) != "CD001" || descriptor[0] == 255) return null;
                if (descriptor[0] != 1) continue;
                if (BitConverter.ToUInt16(descriptor, 128) != Sector) return null;
                current = Parse(descriptor, 156, stream.Length);
                if (current == null) return null;
            }
            foreach (var part in inner.Split('/'))
            {
                if (current == null || !current.Directory) return null;
                current = Entries(stream, current).FirstOrDefault(e => e.Name.Equals(part, StringComparison.OrdinalIgnoreCase));
            }
            return current;
        }
    }
}
