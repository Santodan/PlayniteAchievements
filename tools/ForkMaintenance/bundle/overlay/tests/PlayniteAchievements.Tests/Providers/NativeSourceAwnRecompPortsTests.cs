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

        private static byte[] Trp(string title, string set, params string[] ids)
        {
            var xml = "<trophyconf><npcommid>" + set + "</npcommid><title-name>" + title + "</title-name>" +
                string.Concat(ids.Select(id => "<trophy id=\"" + id + "\" hidden=\"no\" ttype=\"B\"><name>" + title + " " + id + "</name><detail>d</detail></trophy>")) + "</trophyconf>";
            return global::PlayniteAchievements.Providers.Tests.Rpcs3TrophyParserTrpTests.BuildBinaryTrp(1, ("TROPCONF.SFM", Encoding.UTF8.GetBytes(xml)), ("TROP.SFM", Encoding.UTF8.GetBytes(xml)));
        }

        [TestMethod] public void Ps3TextPortPicksTheGameOfItsDiscCopyByName()
        {
            Write("GOWC/disc/PS3_GAME/PARAM.SFO", "x");
            WriteBytes("GOWC/disc/PS3_GAME/TROPDIR/NPWR00684_00/TROPHY.TRP", Trp("God of War", "NPWR00684_00", "000", "001"));
            WriteBytes("GOWC/disc/PS3_GAME/TROPDIR/NPWR00685_00/TROPHY.TRP", Trp("God of War II", "NPWR00685_00", "000", "001", "002"));
            Write("GOWC/port.ini", "[paths]\r\ndisc = disc\r\n");
            Write("GOWC/userdata/trophies/NPWR00684_00.txt", "# God of War\n1 " + Time + " Name\n");
            Write("GOWC/userdata/dev_hdd0/home/00000001/trophy/NPWR00685_00.txt", "# God of War II\n0\n2 " + Time + "\n");
            Assert.AreEqual("ps3recomp", NativeSourceReader.Detect(Path.Combine(_root, "GOWC")));

            var second = Read("GOWC", "God of War II");
            Assert.IsTrue(second.Success, second.Message);
            CollectionAssert.AreEqual(new[] { true, false, true }, second.Achievements.Select(a => a.Unlocked).ToArray());
            Assert.IsNull(second.Achievements[0].Time); Assert.AreEqual(Date, second.Achievements[2].Time);

            var first = Read("GOWC", "Anything", "NPWR00684_00");
            Assert.IsTrue(first.Success, first.Message);
            CollectionAssert.AreEqual(new[] { false, true }, first.Achievements.Select(a => a.Unlocked).ToArray());

            Assert.IsFalse(Read("GOWC", "Something else").Success);
        }

        [TestMethod] public void Ps3TextPortReadsItsDefinitionsFromADiscImage()
        {
            WriteBytes("discs/k2.iso", Iso("NPWR00313_00", Trp("Killzone 2", "NPWR00313_00", "000", "001")));
            Write("K2/k2xpc.cfg", "scan_folder " + Path.Combine(_root, "discs") + "\n");
            Write("K2/userdata/trophies/NPWR00313_00.txt", "# Killzone 2\n0 " + Time + "\n");
            var r = Read("K2");
            Assert.AreEqual("ps3recomp", r.Source, r.Message);
            Assert.IsTrue(r.Success, r.Message);
            CollectionAssert.AreEqual(new[] { true, false }, r.Achievements.Select(a => a.Unlocked).ToArray());
            Assert.AreEqual(Date, r.Achievements[0].Time);
        }

        [TestMethod] public void Ps3TextCutFileFails()
        {
            Assert.ThrowsException<InvalidDataException>(() => NativeSourceReader.ParsePs3Text(""));
            Assert.ThrowsException<InvalidDataException>(() => NativeSourceReader.ParsePs3Text("# t\n1 17925"));
            Assert.AreEqual(0, NativeSourceReader.ParsePs3Text("# t\n").Count);
        }

        // A disc image holding PS3_GAME/TROPDIR/<set>/TROPHY.TRP, one sector per folder from sector 20.
        private static byte[] Iso(string set, byte[] trp)
        {
            const int sector = 2048;
            var image = new byte[24 * sector + trp.Length];
            byte[] Record(string name, uint extent, int length, bool folder)
            {
                var id = Encoding.ASCII.GetBytes(name);
                var record = new byte[(33 + id.Length + 1) & ~1];
                record[0] = (byte)record.Length;
                BitConverter.GetBytes(extent).CopyTo(record, 2); BitConverter.GetBytes(length).CopyTo(record, 10);
                record[25] = (byte)(folder ? 2 : 0); record[32] = (byte)id.Length; id.CopyTo(record, 33);
                return record;
            }
            void Folder(int at, byte[] child)
            {
                var self = Record("\0", (uint)at, sector, true); var parent = Record("\u0001", (uint)at, sector, true);
                self.Concat(parent).Concat(child).ToArray().CopyTo(image, at * sector);
            }
            image[16 * sector] = 1; Encoding.ASCII.GetBytes("CD001").CopyTo(image, 16 * sector + 1);
            BitConverter.GetBytes((ushort)sector).CopyTo(image, 16 * sector + 128);
            Record("\0", 20, sector, true).CopyTo(image, 16 * sector + 156);
            Folder(20, Record("PS3_GAME", 21, sector, true));
            Folder(21, Record("TROPDIR", 22, sector, true));
            Folder(22, Record(set, 23, sector, true));
            Folder(23, Record("TROPHY.TRP;1", 24, trp.Length, false));
            trp.CopyTo(image, 24 * sector);
            return image;
        }

        private static byte[] Sealed(string head, params string[] rows)
        {
            var body = head + "\n" + string.Concat(rows.Select(r => r + "\n"));
            var hash = 0xcbf29ce484222325UL;
            foreach (var b in Encoding.ASCII.GetBytes(body)) hash = unchecked((hash ^ b) * 0x100000001b3UL);
            return Encoding.ASCII.GetBytes(body + "END " + rows.Length + " " + hash.ToString("x16") + "\n");
        }

        [TestMethod] public void SealedPs4FileIsReadAndADamagedOneRefused()
        {
            var bytes = Sealed("ORDER-TROPHIES 1 CUSA00035 NPWR05066_00 36", "0 " + Time, "12 " + Time);
            var unlocks = NativeSourceReader.ParseSealed(bytes);
            CollectionAssert.AreEquivalent(new[] { "0", "12" }, unlocks.Keys);
            Assert.AreEqual(Date, unlocks["12"]);
            Assert.AreEqual(0, NativeSourceReader.ParseSealed(Sealed("ORDER-TROPHIES 1 CUSA00035 NPWR05066_00 36")).Count);
            bytes[bytes.Length - 40] ^= 1;
            Assert.ThrowsException<InvalidDataException>(() => NativeSourceReader.ParseSealed(bytes));
            Assert.ThrowsException<InvalidDataException>(() => NativeSourceReader.ParseSealed(new byte[0]));
        }

        [TestMethod] public void SealedPs4PortMergesItsEditions()
        {
            Write("Order/user/order1886/settings.json", "{\"game_dir\":\"" + Path.Combine(_root, "dump").Replace("\\", "\\\\") + "\"}");
            Write("dump/sce_sys/param.sfo", "x");
            Write("dump/sce_sys/trophy/TROP.XML", "x");
            var definitions = Write("defs.json", "{\"achievements\":[{\"id\":\"0\",\"displayName\":\"A\"},{\"id\":\"1\",\"displayName\":\"B\"},{\"id\":\"2\",\"displayName\":\"C\"}]}");
            WriteBytes("Order/user/order1886/trophies/CUSA00035/NPWR05066_00/user-1/unlocks.txt", Sealed("ORDER-TROPHIES 1 CUSA00035 NPWR05066_00 36", "0 " + (Time + 9)));
            WriteBytes("Order/user/order1886/trophies/CUSA00076/NPWR05066_00/user-1/unlocks.txt", Sealed("ORDER-TROPHIES 1 CUSA00076 NPWR05066_00 36", "0 " + Time, "2 " + Time));
            var root = Path.Combine(_root, "Order");
            Assert.AreEqual("ps4recomp", NativeSourceReader.Detect(root));
            var r = NativeSourceReader.Read(root, new NativeSourceConfiguration { Source = "auto", SchemaPath = definitions }, null);
            Assert.IsTrue(r.Success, r.Message);
            CollectionAssert.AreEqual(new[] { true, false, true }, r.Achievements.Select(a => a.Unlocked).ToArray());
            Assert.AreEqual(Date, r.Achievements[0].Time);
        }

        [TestMethod] public void Gta6RuntimeIsDetectedByItsShadersAndItsRecordersAreMerged()
        {
            var root = Path.Combine(_root, "Vodka");
            Write("Vodka/bin/shader-replace/0123456789abcdef.pixel.dxil", "x");
            Assert.AreEqual("meritline", NativeSourceReader.Detect(root));
            var json = Write("Vodka/data/7952987A/achievements.json", "{\"schema\":1,\"entries\":{\"1\":{\"percent\":100,\"unlocked_at\":" + (Time + 5) + "},\"2\":{\"percent\":40,\"unlocked_at\":0}}}");
            var text = Write("Vodka/data/achievements/progress.txt", "# id percent unlocked_unix\n1 100 " + Time + "\n3 100 0\n");
            CollectionAssert.IsSubsetOf(new[] { json, text }, NativeSourceReader.Gta6RecordFiles(root));
            var broken = Write("broken.txt", "something else");
            var r = new NativeSourceResult { Source = "meritline", Save = broken, ExtraSaves = new List<string> { json, text },
                Achievements = new[] { "1", "2", "3", "4" }.Select(id => new NativeAchievement { Id = id, Name = id, Goal = 100 }).ToList() };
            NativeSourceReader.ReadState(r);
            CollectionAssert.AreEqual(new[] { true, false, true, false }, r.Achievements.Select(a => a.Unlocked).ToArray());
            Assert.AreEqual(Date, r.Achievements[0].Time); Assert.IsNull(r.Achievements[2].Time);
            Assert.AreEqual(40, r.Achievements[1].Progress);
            r.ExtraSaves = new List<string>();
            Assert.ThrowsException<InvalidDataException>(() => NativeSourceReader.ReadState(r));
        }

        [TestMethod] public void NewSourcesAreInTheCatalog()
        {
            foreach (var id in new[] { "savagewind", "supernova1", "supernova2", "nebula" }) Assert.IsNotNull(NativeSourceCatalog.Find(id), id);
        }
    }
}
