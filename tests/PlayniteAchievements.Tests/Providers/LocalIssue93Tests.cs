using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;
using PlayniteAchievements.Models.Achievements;
using PlayniteAchievements.Providers.Exophase;
using PlayniteAchievements.Providers.Local;
using PlayniteAchievements.Services.Images;

namespace PlayniteAchievements.Tests.Providers
{
    [TestClass]
    public class LocalIssue93Tests
    {
        private string _root;

        private sealed class FakeSettings
        {
            public Dictionary<Guid, string> Folders { get; set; } = new Dictionary<Guid, string>();
            public Dictionary<Guid, int> AppIds { get; set; } = new Dictionary<Guid, int>();
        }

        [TestInitialize]
        public void Setup()
        {
            _root = Path.Combine(Path.GetTempPath(), "issue93-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_root);
        }

        [TestCleanup]
        public void Cleanup() => Directory.Delete(_root, true);

        [TestMethod]
        public void ReAddedGame_ReceivesItsOverridesAndUnlocks()
        {
            Guid oldId = Guid.NewGuid(), newId = Guid.NewGuid();
            var settings = new FakeSettings();
            settings.Folders[oldId] = @"D:\saves";
            settings.AppIds[oldId] = 480;
            var archive = new LocalRemovedGameArchive(_root);
            var entry = new LocalRemovedGame
            {
                GameId = oldId, Name = "Sonic the Hedgehog (2006)",
                Overrides = LocalRemovedGameArchive.TakeOverrides(settings, oldId)
            };
            entry.Unlocks["a"] = null;
            archive.Add(entry);
            Assert.AreEqual(0, settings.Folders.Count);
            Assert.AreEqual(0, settings.AppIds.Count);

            Assert.IsNull(archive.Claim(Guid.NewGuid(), "Sonic Unleashed", null, null));
            var claimed = archive.Claim(newId, "Sonic the Hedgehog", null, new[] { "x360" });
            Assert.IsNotNull(claimed);
            Assert.IsTrue(LocalRemovedGameArchive.RestoreOverrides(settings, newId, claimed.Overrides));
            Assert.AreEqual(@"D:\saves", settings.Folders[newId]);
            Assert.AreEqual(480, settings.AppIds[newId]);

            claimed.Overrides.Clear();
            archive.Complete(claimed);
            Assert.AreEqual(1, archive.Claim(newId, "Renamed since", null, null).Unlocks.Count);
            Assert.IsNull(archive.Claim(Guid.NewGuid(), "Sonic the Hedgehog", null, null), "A claimed entry belongs to one game.");

            claimed.Unlocks.Clear();
            archive.Complete(claimed);
            Assert.IsNull(archive.Claim(newId, "Sonic the Hedgehog", null, null));
        }

        [TestMethod]
        public void SameTitleOnAnotherPlatformAndFolder_IsNotTheSameGame()
        {
            var entry = new LocalRemovedGame { Name = "Black", InstallDirectory = @"D:\Black\", Platforms = new List<string> { "ps2" } };
            Assert.IsFalse(LocalRemovedGameArchive.IsSameGame(entry, "Black", @"D:\Other", new[] { "pc" }));
            Assert.IsTrue(LocalRemovedGameArchive.IsSameGame(entry, "Black", @"d:\black", new[] { "pc" }));
            Assert.IsTrue(LocalRemovedGameArchive.IsSameGame(entry, "BLACK", null, new[] { "PS2" }));
        }

        [TestMethod]
        public void GameJoltIcons_AreStaleWhenTheAddressChanges_OrAnUnrecordedHiddenTrophyIsUnlocked()
        {
            var game = Guid.NewGuid();
            var store = new GameJoltRevealedIcons(_root);
            var secret = new AchievementDetail { ApiName = "1", Hidden = true, Unlocked = true, UnlockedIconPath = "https://x/placeholder.png" };
            var locked = new AchievementDetail { ApiName = "2", Hidden = true, UnlockedIconPath = "https://x/placeholder.png" };

            CollectionAssert.AreEqual(new[] { "1" }, store.Update(game, new[] { secret, locked }));
            Assert.AreEqual(0, store.Update(game, new[] { secret, locked }).Count);
            locked.UnlockedIconPath = "https://x/real.png";
            CollectionAssert.AreEqual(new[] { "2" }, store.Update(game, new[] { secret, locked }));
        }

        [TestMethod]
        public void ExophaseBreaker_PausesAfterRepeatedChallenges()
        {
            var now = new DateTime(2026, 1, 1);
            var breaker = new ExophaseBlockBreaker(() => now);
            Assert.IsFalse(breaker.RecordChallenge());
            Assert.IsFalse(breaker.RecordChallenge());
            Assert.IsFalse(breaker.IsOpen);
            Assert.IsTrue(breaker.RecordChallenge());
            Assert.IsTrue(breaker.IsOpen);
            now += ExophaseBlockBreaker.Cooldown;
            Assert.IsFalse(breaker.IsOpen);
            breaker.RecordSuccess();
            Assert.IsFalse(breaker.RecordChallenge());
        }
    }
}
