using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PlayniteAchievements.Providers.Local;

namespace PlayniteAchievements.Tests.Providers
{
    // Stat -> achievement links for OnlineFix/CODEX Stats.ini when no Steam appcache schema exists (#97).
    [TestClass]
    public class AwnStatLinkInferenceTests
    {
        private static Dictionary<string, int> Counters(params (string Name, int Max)[] items) =>
            items.ToDictionary(i => i.Name, i => i.Max, StringComparer.OrdinalIgnoreCase);

        private static Dictionary<string, AwnStatLink> Infer(Dictionary<string, int> counters, IEnumerable<string> allNames, params string[] stats) =>
            AwnStatLinkInference.Infer(counters, allNames.ToList(), stats, new Dictionary<string, AwnStatLink>(StringComparer.OrdinalIgnoreCase));

        [TestMethod]
        public void ForzaHorizon6NumberedStatsLinkToTheSameAchievementNumber()
        {
            var counters = Enumerable.Range(1, 57).ToDictionary(i => "ACHIEVEMENT_" + i, i => 100, StringComparer.OrdinalIgnoreCase);
            var links = Infer(counters, counters.Keys, "stat_56", "stat_27", "stat_28", "stat_1");

            Assert.AreEqual(4, links.Count);
            Assert.AreEqual("stat_56", links["ACHIEVEMENT_56"].StatName);
            Assert.AreEqual("stat_28", links["ACHIEVEMENT_28"].StatName);
            Assert.AreEqual(100, links["ACHIEVEMENT_1"].Maximum);
        }

        [TestMethod]
        public void StatEndingInTheAchievementNameLinksAsAwnDoes()
        {
            var counters = Counters(("ACH_19", 10), ("ACH_2", 5));
            var links = Infer(counters, new[] { "ACH_19", "ACH_2", "ACH_1" }, "rmostat_rank_rmo_ach_19");

            Assert.AreEqual(1, links.Count);
            Assert.AreEqual("rmostat_rank_rmo_ach_19", links["ACH_19"].StatName);
            Assert.AreEqual(10, links["ACH_19"].Maximum);
        }

        [TestMethod]
        public void MixedStatNamesAreNotGuessed()
        {
            var counters = Counters(("ACH_1", 10), ("ACH_2", 10));
            Assert.AreEqual(0, Infer(counters, counters.Keys, "stat_1", "kills").Count);
        }

        [TestMethod]
        public void StatNumberWithoutACounterAchievementLinksNothing()
        {
            var counters = Counters(("ACH_1", 10), ("ACH_2", 10));
            Assert.AreEqual(0, Infer(counters, counters.Keys, "stat_1", "stat_9").Count);
        }

        [TestMethod]
        public void NonCounterAchievementWithTheSameNumberBlocksTheLink()
        {
            var counters = Counters(("ACH_1", 10));
            Assert.AreEqual(0, Infer(counters, new[] { "ACH_1", "ACH_2" }, "stat_2").Count);
        }

        [TestMethod]
        public void AchievementAlreadyLinkedIsLeftAlone()
        {
            var counters = Counters(("ACH_1", 10), ("ACH_2", 10));
            var existing = new Dictionary<string, AwnStatLink>(StringComparer.OrdinalIgnoreCase)
            {
                ["ACH_1"] = new AwnStatLink { StatName = "stat_1", Maximum = 10 }
            };

            var links = AwnStatLinkInference.Infer(counters, counters.Keys.ToList(), new[] { "stat_2" }, existing);

            Assert.AreEqual(1, links.Count);
            Assert.AreEqual("stat_2", links["ACH_2"].StatName);
        }

        [TestMethod]
        public void GamesInfosDatasThresholdsBecomeLinks()
        {
            var links = AwnStatLinkInference.ParseGamesInfosDatas(
                "[{\"name\":\"A\",\"stats_thresholds\":[{\"stat_name\":\"s_a\",\"min_val\":0,\"max_val\":25}]}," +
                "{\"name\":\"B\"},{\"name\":\"C\",\"stats_thresholds\":[{\"stat_name\":\"s_c\",\"max_val\":0}]}]");

            Assert.AreEqual(1, links.Count);
            Assert.AreEqual("s_a", links["A"].StatName);
            Assert.AreEqual(25, links["A"].Maximum);
        }
    }
}
