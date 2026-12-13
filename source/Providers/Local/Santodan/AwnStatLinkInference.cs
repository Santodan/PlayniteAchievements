using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace PlayniteAchievements.Providers.Local
{
    // achievement api name -> the stat that drives it and the goal that unlocks it.
    internal sealed class AwnStatLink
    {
        public string StatName;
        public int Maximum;
    }

    // Pure stat-link rules, kept apart from LocalSavesProvider so they can be tested on their own.
    internal static class AwnStatLinkInference
    {
        private static readonly Regex AwnTrailingNumberPattern = new Regex(@"^(.*?)(\d+)$", RegexOptions.Compiled);

        internal static int ToGoal(double value)
        {
            var rounded = Math.Round(value);
            return rounded >= int.MaxValue ? int.MaxValue : rounded <= 0 ? 0 : (int)rounded;
        }

        // Links for the stats the file holds that nothing else tied, never a guess between two
        // candidates: a wrong link is worse than none (AWN inferStatLinks).
        internal static Dictionary<string, AwnStatLink> Infer(
            IReadOnlyDictionary<string, int> counters,
            IReadOnlyCollection<string> allAchievementNames,
            IReadOnlyCollection<string> unlinkedStats,
            IReadOnlyDictionary<string, AwnStatLink> existing)
        {
            var result = new Dictionary<string, AwnStatLink>(StringComparer.OrdinalIgnoreCase);
            if (counters == null || counters.Count == 0 || unlinkedStats == null || unlinkedStats.Count == 0)
            {
                return result;
            }

            var tied = new HashSet<string>(existing?.Keys ?? Enumerable.Empty<string>(), StringComparer.OrdinalIgnoreCase);
            var untied = counters.Where(c => !tied.Contains(c.Key) && c.Value > 0).ToList();
            var everyName = (allAchievementNames != null && allAchievementNames.Count > 0 ? allAchievementNames : counters.Keys.ToList()).ToList();

            bool Owns(string stat, string name) =>
                string.Equals(stat, name, StringComparison.OrdinalIgnoreCase) ||
                stat.EndsWith("_" + name, StringComparison.OrdinalIgnoreCase);

            var usedStats = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var counter in untied)
            {
                var candidates = unlinkedStats.Where(s => Owns(s, counter.Key)).ToList();
                if (candidates.Count != 1 || everyName.Count(n => Owns(candidates[0], n)) != 1)
                {
                    continue;
                }

                result[counter.Key] = new AwnStatLink { StatName = candidates[0], Maximum = counter.Value };
                usedStats.Add(candidates[0]);
            }

            // Numbered series on both sides: every remaining stat is "<one prefix><N>", every
            // remaining counter achievement is "<one prefix><N>", each N appears once per side and
            // every stat's N belongs to a counter achievement.
            var remainingStats = unlinkedStats.Where(s => !usedStats.Contains(s)).ToList();
            var remainingCounters = untied.Where(c => !result.ContainsKey(c.Key)).ToList();
            if (remainingStats.Count == 0 || remainingCounters.Count == 0)
            {
                return result;
            }

            var statNumbers = NumberedSeries(remainingStats);
            var counterNumbers = NumberedSeries(remainingCounters.Select(c => c.Key));
            if (statNumbers == null || counterNumbers == null || statNumbers.Count > counterNumbers.Count)
            {
                return result;
            }

            // An achievement outside the counters that shares their spelling and a stat's number
            // would make the number ambiguous.
            var counterPrefix = AwnTrailingNumberPattern.Match(remainingCounters[0].Key).Groups[1].Value;
            var counterNames = new HashSet<string>(counters.Keys, StringComparer.OrdinalIgnoreCase);
            foreach (var name in everyName.Where(n => !counterNames.Contains(n)))
            {
                var match = AwnTrailingNumberPattern.Match(name);
                if (match.Success &&
                    string.Equals(match.Groups[1].Value, counterPrefix, StringComparison.OrdinalIgnoreCase) &&
                    int.TryParse(match.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) &&
                    statNumbers.ContainsKey(number))
                {
                    return result;
                }
            }

            if (statNumbers.Keys.Any(number => !counterNumbers.ContainsKey(number)))
            {
                return result;
            }

            foreach (var pair in statNumbers)
            {
                var achievement = counterNumbers[pair.Key];
                result[achievement] = new AwnStatLink { StatName = pair.Value, Maximum = counters[achievement] };
            }

            return result;
        }

        // number -> name when every name is one shared prefix plus a distinct number, else null.
        private static Dictionary<int, string> NumberedSeries(IEnumerable<string> names)
        {
            var series = new Dictionary<int, string>();
            string prefix = null;
            foreach (var name in names)
            {
                var match = AwnTrailingNumberPattern.Match(name ?? string.Empty);
                if (!match.Success ||
                    !int.TryParse(match.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
                {
                    return null;
                }

                var namePrefix = match.Groups[1].Value;
                if (prefix == null)
                {
                    prefix = namePrefix;
                }
                else if (!string.Equals(prefix, namePrefix, StringComparison.OrdinalIgnoreCase))
                {
                    return null;
                }

                if (series.ContainsKey(number))
                {
                    return null;
                }

                series[number] = name;
            }

            return series.Count > 0 ? series : null;
        }

        internal static Dictionary<string, AwnStatLink> ParseGamesInfosDatas(string json)
        {
            var links = new Dictionary<string, AwnStatLink>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in (JToken.Parse(json ?? "[]") as JArray ?? new JArray()).OfType<JObject>())
            {
                var name = ((string)item["name"])?.Trim();
                var threshold = (item["stats_thresholds"] as JArray)?.OfType<JObject>().FirstOrDefault();
                var statName = ((string)threshold?["stat_name"])?.Trim();
                if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(statName) || links.ContainsKey(name) ||
                    !double.TryParse(Convert.ToString(threshold["max_val"], CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out var max) ||
                    !(max >= 1))
                {
                    continue;
                }

                links[name] = new AwnStatLink { StatName = statName, Maximum = ToGoal(max) };
            }

            return links;
        }
    }
}
