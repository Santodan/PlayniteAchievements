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
    // Ports added by Achievement Watcher Next after 3.13.1 (app/parser). Files are only read, never run or written.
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
    }
}
