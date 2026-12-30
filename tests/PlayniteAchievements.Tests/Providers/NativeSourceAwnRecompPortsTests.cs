using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PlayniteAchievements.Providers.Local;

namespace PlayniteAchievements.Tests.Providers
{
    // Ports added by Achievement Watcher Next after 3.13.1 (NativeSourceReader.AwnRecompPorts.cs).
    [TestClass]
    public class NativeSourceAwnRecompPortsTests
    {
        private const long Time = 1792512020;
        private static readonly DateTime Date = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(Time);
        private string _root;
        [TestInitialize] public void Initialize() { _root = Path.Combine(Path.GetTempPath(), "PlayAchRecomp-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(_root); }
        [TestCleanup] public void Cleanup() { Directory.Delete(_root, true); }
        private string Write(string name, string text) => WriteBytes(name, new UTF8Encoding(false).GetBytes(text));
        private string WriteBytes(string name, byte[] bytes) { var file = Path.GetFullPath(Path.Combine(_root, name)); Directory.CreateDirectory(Path.GetDirectoryName(file)); File.WriteAllBytes(file, bytes); return file; }
        private NativeSourceResult Read(string folder, string gameName = null, string collection = "") => NativeSourceReader.Read(Path.Combine(_root, folder),
            new NativeSourceConfiguration { Source = "auto", CollectionGame = collection }, Path.Combine(_root, "cache"), context: gameName == null ? null : new NativeSourceReadContext { GameName = gameName });

        [TestMethod] public void SavageWindIsDetectedAndKeepsTheEarliestTimeAcrossSaves()
        {
            Write("BotW/savagewind.exe", "MZ");
            Write("BotW/achievements.txt", "# Savage Wind achievements\n@save 1\nshrine_1\t" + (Time + 50) + "\n!x\nshrine_1\t" + Time + "\nbeedle\t0\nnot_listed\t5\n");
            var r = Read("BotW");
            Assert.AreEqual("savagewind", r.Source, r.Message);
            Assert.IsTrue(r.Success, r.Message);
            Assert.AreEqual(67, r.Achievements.Count);
            Assert.AreEqual(Date, r.Achievements.Single(a => a.Id == "shrine_1").Time);
            var beedle = r.Achievements.Single(a => a.Id == "beedle");
            Assert.IsTrue(beedle.Unlocked); Assert.IsNull(beedle.Time);
            Assert.AreEqual(2, r.Achievements.Count(a => a.Unlocked));
        }

        [TestMethod] public void SuperNovaReadsEitherLocationWithBadgeIcons()
        {
            Write("SMG1/nova1recomp.exe", "MZ");
            Write("SMG1/user/achievements-smg1.txt", "# header\ngateway " + Time + "\ngateway 5\nterrace 17925");
            var r = Read("SMG1");
            Assert.AreEqual("supernova1", r.Source, r.Message);
            Assert.IsTrue(r.Success, r.Message);
            Assert.AreEqual(117, r.Achievements.Count);
            var gateway = r.Achievements.Single(a => a.Unlocked);
            Assert.AreEqual("gateway", gateway.Id); Assert.AreEqual(Date, gateway.Time);
            Assert.AreEqual("https://media.retroachievements.org/Badge/663014.png", gateway.Icon);

            Write("SMG2/nova2recomp.exe", "MZ");
            Write("SMG2/achievements-smg2.txt", "star_1 " + Time + "\n");
            r = Read("SMG2");
            Assert.AreEqual("supernova2", r.Source, r.Message);
            Assert.AreEqual(84, r.Achievements.Count);
            Assert.AreEqual("star_1", r.Achievements.Single(a => a.Unlocked).Id);
        }

        [TestMethod] public void NebulaNeedsItsOwnFilesAndReadsAPortableCopy()
        {
            Write("Other/Nebula.exe", "MZ");
            Assert.AreNotEqual("nebula", NativeSourceReader.Detect(Path.Combine(_root, "Other")));

            Write("Nebula/portable.txt", "");
            Write("Nebula/versions/2.0.0/Nebula.exe", "MZ");
            Write("Nebula/versions/2.0.0/smg_game.dll", "MZ");
            var save = Write("Nebula/data/achievements.ini", "# generation 4\nfirst_star=2026-10-20T10:00:00Z\n[kept]\nmod:thing=2026-10-20T10:00:00Z\ngateway=?\n");
            var r = Read("Nebula/versions/2.0.0");
            Assert.AreEqual("nebula", r.Source, r.Message);
            Assert.IsTrue(r.Success, r.Message);
            Assert.AreEqual(save, r.Save);
            Assert.AreEqual(35, r.Achievements.Count);
            Assert.AreEqual(new DateTime(2026, 10, 20, 10, 0, 0, DateTimeKind.Utc), r.Achievements.Single(a => a.Id == "first_star").Time);
            var gateway = r.Achievements.Single(a => a.Id == "gateway");
            Assert.IsTrue(gateway.Unlocked); Assert.IsNull(gateway.Time);
            Assert.AreEqual(2, r.Achievements.Count(a => a.Unlocked));
        }

        [TestMethod] public void TornTextPortFilesFailInsteadOfRelocking()
        {
            foreach (var bad in new[]
            {
                new[] { "savagewind", "" }, new[] { "savagewind", "# Savage Wind achievements\nshrine_1\t17" }, new[] { "savagewind", "# Savage Wind achievements\nshrine_1 17\n" },
                new[] { "supernova1", "gateway 17" }, new[] { "supernova2", "star_1\n" },
                new[] { "nebula", "first_star=2026-10-20T10:00:00Z\n" }, new[] { "nebula", "# generation 4\nfirst_st" }, new[] { "nebula", "# generation 4\n=x\n" }
            })
                Assert.ThrowsException<InvalidDataException>(() => NativeSourceReader.ParseTextPort(bad[0], bad[1]), bad[0] + ": " + bad[1]);
        }

        [TestMethod] public void NewSourcesAreInTheCatalog()
        {
            foreach (var id in new[] { "savagewind", "supernova1", "supernova2", "nebula" }) Assert.IsNotNull(NativeSourceCatalog.Find(id), id);
        }
    }
}
