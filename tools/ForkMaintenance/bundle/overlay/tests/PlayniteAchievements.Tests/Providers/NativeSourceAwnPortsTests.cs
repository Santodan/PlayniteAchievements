using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;
using PlayniteAchievements.Providers.Local;

namespace PlayniteAchievements.Tests.Providers
{
    // Sources ported from Achievement Watcher Next 3.13 (NativeSourceReader.AwnPorts.cs).
    [TestClass]
    public class NativeSourceAwnPortsTests
    {
        private string _root;
        [TestInitialize] public void Initialize() { _root = Path.Combine(Path.GetTempPath(), "PlayAchAwn-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(_root); }
        [TestCleanup] public void Cleanup() { Directory.Delete(_root, true); }
        private string Write(string name, string text) { var file = Path.GetFullPath(Path.Combine(_root, name)); Directory.CreateDirectory(Path.GetDirectoryName(file)); File.WriteAllText(file, text); return file; }
        private string WriteBytes(string name, byte[] bytes) { var file = Path.GetFullPath(Path.Combine(_root, name)); Directory.CreateDirectory(Path.GetDirectoryName(file)); File.WriteAllBytes(file, bytes); return file; }
        private static List<NativeAchievement> Rows(params string[] ids) => ids.Select(id => new NativeAchievement { Id = id, Name = id }).ToList();
        private static byte[] U32Le(uint v) => BitConverter.GetBytes(v);
        private static byte[] U64Le(ulong v) => BitConverter.GetBytes(v);
        private static byte[] U32Be(uint v) => Enumerable.Reverse(BitConverter.GetBytes(v)).ToArray();

        [TestMethod] public void ProtoAchievementsReadsUnlockedSectionsWithTheirLocalTime()
        {
            var unlocks = NativeSourceReader.ParseProtoAchievements("[General]\nversion=1\n\n[ERRAND_BOY]\nunlocked=1\nunlocked_at=2026-11-02 21:15:07 (Slot 2)\n[ON_INSTINCT]\nunlocked=0\nunlocked_at=\n");
            Assert.IsTrue(unlocks["ERRAND_BOY"].Key);
            Assert.AreEqual(new DateTime(2026, 11, 2, 21, 15, 7, DateTimeKind.Local).ToUniversalTime(), unlocks["ERRAND_BOY"].Value);
            Assert.IsFalse(unlocks["ON_INSTINCT"].Key);
            Assert.IsFalse(unlocks.ContainsKey("General"));
        }
        [TestMethod] public void ProtoAchievementsTornFileFailsInsteadOfRelocking()
        {
            Assert.ThrowsException<InvalidDataException>(() => NativeSourceReader.ParseProtoAchievements("[General]\nversion=1\n"));
            Assert.ThrowsException<InvalidDataException>(() => NativeSourceReader.ParseProtoAchievements("[ERRAND_BOY]\nunlo"));
        }
        [TestMethod] public void ProtoAchievementsDetectedAndReadThroughTheBundledList()
        {
            Write("Prototype/prototypef.exe", "MZ");
            Write("Prototype/ProtoAchievementsDisplay.ini", "[General]\n[ERRAND_BOY]\nunlocked=true\nunlocked_at=1792512020\n[CROSSING_THE_T]\nunlocked=0\n");
            var result = NativeSourceReader.Read(Path.Combine(_root, "Prototype"), new NativeSourceConfiguration { Source = "auto" }, null);
            Assert.AreEqual("protoachievements", result.Source, result.Message);
            Assert.IsTrue(result.Success, result.Message);
            Assert.AreEqual(41, result.Achievements.Count);
            var boy = result.Achievements.Single(a => a.Id == "ERRAND_BOY");
            Assert.IsTrue(boy.Unlocked); Assert.IsTrue(boy.Hidden); Assert.AreEqual(2026, boy.Time.Value.Year);
            StringAssert.StartsWith(boy.Icon, "https://m.exophase.com/psn/awards/m/");
            Assert.IsFalse(result.Achievements.Single(a => a.Id == "CROSSING_THE_T").Unlocked);
        }

        [TestMethod] public void MeritlineKeepsHighestPercentAndEarliestUnlock()
        {
            var progress = NativeSourceReader.ParseMeritline("# id percent unlocked_unix\n1 100 1792512020\n1 40 1792512999\n2 35 0\n99 100 1792512020\nnoise\n", 54);
            Assert.AreEqual(100, progress[1].Key); Assert.AreEqual(1792512020L, progress[1].Value);
            Assert.AreEqual(35, progress[2].Key); Assert.AreEqual(0L, progress[2].Value);
            Assert.IsFalse(progress.ContainsKey(99));
            Assert.ThrowsException<InvalidDataException>(() => NativeSourceReader.ParseMeritline("not meritline", 54));
        }
        [TestMethod] public void MeritlineStateGivesPercentProgressToLockedAchievements()
        {
            var r = new NativeSourceResult { Source = "meritline", Save = Write("progress.txt", "# id percent unlocked_unix\n1 100 1792512020\n2 35 0\n"),
                Achievements = new[] { "1", "2", "3" }.Select(id => new NativeAchievement { Id = id, Name = id, Goal = 100 }).ToList() };
            NativeSourceReader.ReadState(r);
            Assert.IsTrue(r.Achievements[0].Unlocked); Assert.IsNotNull(r.Achievements[0].Time);
            Assert.IsFalse(r.Achievements[1].Unlocked); Assert.AreEqual(35, r.Achievements[1].Progress);
            Assert.IsFalse(r.Achievements[2].Unlocked);
        }

        [TestMethod] public void XexRecompBinKeepsEarliestTimeAndRefusesTornRecords()
        {
            var bytes = U32Le(7).Concat(new byte[4]).Concat(U64Le(1792512999)).Concat(U32Le(7)).Concat(new byte[4]).Concat(U64Le(1792512020)).Concat(U32Le(9)).Concat(new byte[4]).Concat(U64Le(0)).ToArray();
            var unlocked = NativeSourceReader.ParseXexRecompBin(bytes);
            Assert.AreEqual(new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(1792512020), unlocked["7"]);
            Assert.IsNull(unlocked["9"]);
            Assert.ThrowsException<InvalidDataException>(() => NativeSourceReader.ParseXexRecompBin(bytes.Take(20).ToArray()));
        }
        [TestMethod] public void XexRecompTitleComesFromDefaultXexHeader()
        {
            var header = new byte[0x40];
            Encoding.ASCII.GetBytes("XEX2").CopyTo(header, 0);
            U32Be(0x40).CopyTo(header, 0x08); U32Be(1).CopyTo(header, 0x14);
            U32Be(0x00040006).CopyTo(header, 0x18); U32Be(0x28).CopyTo(header, 0x1c);
            U32Be(0x5451082A).CopyTo(header, 0x28 + 0x0c);
            WriteBytes("SaintsRow/assets/default.xex", header);
            Write("SaintsRow/sr2.exe", "MZ");
            WriteBytes("SaintsRow/hdd/achievements.bin", new byte[0]);
            Assert.AreEqual("5451082A", NativeSourceReader.XexRecompTitle(Path.Combine(_root, "SaintsRow")));
            Assert.AreEqual("x360recomp", NativeSourceReader.Detect(Path.Combine(_root, "SaintsRow")));
        }
        [TestMethod] public void XexRecompTitleFallsBackToTheBootLog()
        {
            Write("Game/logs/run.log", "[info] boot: title 545107FD (game)\n");
            Assert.AreEqual("545107FD", NativeSourceReader.XexRecompTitle(Path.Combine(_root, "Game")));
        }

        [TestMethod] public void RehookedIsDetectedAndMergesEveryIdList()
        {
            var root = Path.Combine(_root, "GOW3");
            Write("GOW3/eboot.bin", "x");
            var main = Write("GOW3/_rehooked_/saves/trophies.txt", "0\n3 5\n");
            var pending = Write("GOW3/_rehooked_/saves/trophies.pending", "7\n");
            var journal = Write("GOW3/_rehooked_/saves/trophies.pending.d/12", "12\n");
            Assert.AreEqual("ps4recomp", NativeSourceReader.Detect(root));
            CollectionAssert.IsSubsetOf(new[] { main, pending, journal }, NativeSourceReader.RehookedFiles(root));
            var r = new NativeSourceResult { Source = "ps4recomp", Port = "rehooked", Save = main, ExtraSaves = new List<string> { pending, journal }, Achievements = Rows("0", "3", "5", "7", "12", "13") };
            NativeSourceReader.ReadState(r);
            CollectionAssert.AreEqual(new[] { true, true, true, true, true, false }, r.Achievements.Select(a => a.Unlocked).ToArray());
            Assert.IsTrue(r.Achievements.All(a => a.Time == null));
        }

        [TestMethod] public void LanternPackageIsDetectedAsPs4Port()
        {
            Write("BB/package.json", "{\"engine\":\"lantern\",\"version\":\"1.2.0\"}");
            Write("BB/engine/out/bb-probe.exe", "MZ");
            Assert.AreEqual("ps4recomp", NativeSourceReader.Detect(Path.Combine(_root, "BB")));
            Write("Other/package.json", "{\"engine\":\"electron\",\"version\":\"1.2.0\"}");
            Write("Other/engine/out/bb-probe.exe", "MZ");
            Assert.IsFalse(NativeSourceReader.IsLantern(Path.Combine(_root, "Other")));
        }

        [TestMethod] public void UnchartedSessionHeaderNamesTheCollectionGame()
        {
            var log = "=== Uncharted Port 1.0: Uncharted 2 (uc2) ===\nRuntime: trophy 4 unlocked\n=== Uncharted Port 1.0: Uncharted 3 (uc3) ===\nRuntime: trophy 6 unlocked\n";
            var r = new NativeSourceResult { Source = "ps4recomp", Root = Path.Combine(_root, "UC"), CollectionGame = "u2", Save = Write("UC/last_run.log", log), Achievements = Rows("4", "6") };
            NativeSourceReader.ReadState(r);
            Assert.IsTrue(r.Achievements[0].Unlocked); Assert.IsFalse(r.Achievements[1].Unlocked);
        }
        [TestMethod] public void Ps4LogReadsMillisecondUnlockTimes()
        {
            var r = new NativeSourceResult { Source = "ps4recomp", Save = Write("trophies.log", "3 1792512020123\n"), Achievements = Rows("3") };
            NativeSourceReader.ReadState(r);
            Assert.AreEqual(new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(1792512020), r.Achievements[0].Time);
        }

        [TestMethod] public void Ps3SetBesideTheUnlockJsonIsItsDefinition()
        {
            var root = Path.Combine(_root, "Ascension");
            var save = Write("Ascension/gamedata/trophies/NPWR04567.json", "{\"trophies\":[]}");
            Write("Ascension/gamedata/trophies/NPWR04567_00/TROPCONF.SFM", "<x/>");
            var trop = Write("Ascension/gamedata/trophies/NPWR04567_00/TROP.SFM", "<x/>");
            Write("Ascension/gamedata/trophies/NPWR09999_00/TROPCONF.SFM", "<x/>");
            Write("Ascension/gamedata/trophies/NPWR09999_00/TROP.SFM", "<x/>");
            CollectionAssert.AreEqual(new[] { trop }, NativeSourceReader.Ps3SetDefinitions(root, new[] { save }));
        }
        [TestMethod] public void Ps3LauncherPortReadsGameFolderAndItsDevHddCopy()
        {
            var root = Path.Combine(_root, "Infamous2");
            var save = Write("Infamous2/game/gamedata/trophies/NPWR01234.json", "{\"trophies\":[]}");
            Write("Infamous2/game/gamedata/dev_hdd0/home/00000001/trophy/NPWR01234_00/TROPCONF.SFM", "<x/>");
            var trop = Write("Infamous2/game/gamedata/dev_hdd0/home/00000001/trophy/NPWR01234_00/TROP.SFM", "<x/>");
            Write("Infamous2/game/gamedata/dev_hdd0/home/00000001/trophy/NPWR01234_00/TROPUSR.DAT", "x");
            Assert.AreEqual("ps3recomp", NativeSourceReader.Detect(root));
            CollectionAssert.Contains(NativeSourceReader.Ps3Saves(root).ToList(), save);
            CollectionAssert.AreEqual(new[] { trop }, NativeSourceReader.Ps3SetDefinitions(root, new[] { save }));
        }

        private static uint Crc32(byte[] data, int length)
        {
            var crc = 0xFFFFFFFFu;
            for (var i = 0; i < length; i++) { crc ^= data[i]; for (var k = 0; k < 8; k++) crc = (crc & 1) != 0 ? 0xEDB88320 ^ (crc >> 1) : crc >> 1; }
            return crc ^ 0xFFFFFFFFu;
        }
        private static byte[] EvacRecord(int index, uint id, ulong micros)
        {
            var record = new byte[64];
            Encoding.ASCII.GetBytes("KTTRP001").CopyTo(record, 0);
            U32Le(id).CopyTo(record, 40); U64Le(micros).CopyTo(record, 48); U32Le((uint)index + 1).CopyTo(record, 56);
            U32Le(Crc32(record, 60)).CopyTo(record, 60);
            return record;
        }
        [TestMethod] public void EvacUnlocksDecodeSealedRecordsAndRefuseABrokenOne()
        {
            var bytes = EvacRecord(0, 3, 1792512020UL * 1000000).Concat(EvacRecord(1, 5, 1792512999UL * 1000000)).ToArray();
            var unlocked = NativeSourceReader.ParseEvacUnlocks(bytes);
            Assert.AreEqual(new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(1792512020), unlocked["3"]);
            Assert.IsTrue(unlocked.ContainsKey("5"));
            bytes[70] ^= 0xFF;
            Assert.IsNull(NativeSourceReader.ParseEvacUnlocks(bytes));
            Assert.AreEqual(1, NativeSourceReader.ParseEvacUnlocks(EvacRecord(0, 3, 1792512020UL * 1000000).Concat(new byte[10]).ToArray()).Count);
        }
        private static byte[] Sfo(string titleId)
        {
            var key = Encoding.ASCII.GetBytes("TITLE_ID\0");
            var value = Encoding.ASCII.GetBytes(titleId + "\0");
            const int keys = 20 + 16;
            var values = keys + key.Length + 3;
            var b = new byte[values + value.Length];
            b[1] = (byte)'P'; b[2] = (byte)'S'; b[3] = (byte)'F';
            U32Le((uint)keys).CopyTo(b, 8); U32Le((uint)values).CopyTo(b, 12); U32Le(1).CopyTo(b, 16);
            U32Le((uint)value.Length).CopyTo(b, 24);
            key.CopyTo(b, keys); value.CopyTo(b, values);
            return b;
        }
        [TestMethod] public void EvacCatalogueListsItsReadablePs4GameAndPicksByName()
        {
            var root = Path.Combine(_root, "EVAC");
            Write("EVAC/EVAC PC LABEL.exe", "MZ");
            Write("EVAC/games/catalogue.json", "{\"games\":[{\"id\":\"kz2\",\"name\":\"Killzone 2\",\"backend\":\"ps4\",\"integrated\":true,\"dataDirectory\":\"game-data/kz2\"},{\"id\":\"soon\",\"backend\":\"ps4\",\"integrated\":true,\"comingSoon\":true,\"dataDirectory\":\"game-data/soon\"},{\"id\":\"esc\",\"backend\":\"ps4\",\"integrated\":true,\"dataDirectory\":\"../outside\"}]}");
            WriteBytes("EVAC/game-data/kz2/sce_sys/param.sfo", Sfo("CUSA01234"));
            Assert.AreEqual("evac", NativeSourceReader.Detect(root));
            var games = NativeSourceReader.EvacGames(root);
            Assert.AreEqual(1, games.Count);
            Assert.AreEqual("CUSA01234", games[0].TitleId);
            var files = NativeSourceReader.EvacPs4UnlockFiles(games[0], 0);
            Assert.AreEqual(0, files.Count);
            Directory.CreateDirectory(Path.Combine(root, "user-data", "kz2", "default"));
            StringAssert.EndsWith(NativeSourceReader.EvacPs4UnlockFiles(games[0], 0)[0], Path.Combine("default", "profiles", "1000", "CUSA01234", "trophy", "service-0", "unlocks.bin"));
        }

        [TestMethod] public void CogboxCatalogReadsEntriesAndRefusesAnotherTitle()
        {
            var catalog = Write("COG/achievements/4D53082D/catalog.txt", "# COGBox achievement catalog 1\ntitle=0x4D53082D\ngame=Gears of War 2\nlanguage=1\n[achievement]\nid=1\nlabel=Tour of Duty\ndescription=Finish the campaign\\non Normal\nunachieved=Finish it\ngamerscore=20\nflags=8\nimage=1\n[achievement]\nid=2\nlabel=Secret\ndescription=\nunachieved=Hidden one\ngamerscore=10\nflags=0\nimage=2\n");
            var rows = NativeSourceReader.CogboxCatalog(catalog, "4D53082D");
            Assert.AreEqual(2, rows.Count);
            Assert.AreEqual("Finish the campaign\non Normal", rows[0].Description); Assert.AreEqual(20, rows[0].Points); Assert.IsFalse(rows[0].Hidden);
            Assert.AreEqual("Hidden one", rows[1].Description); Assert.IsTrue(rows[1].Hidden);
            Assert.ThrowsException<InvalidDataException>(() => NativeSourceReader.CogboxCatalog(catalog, "4D5307D5"));
        }
        [TestMethod] public void CogboxListsInstalledGamesWithTheirProfiles()
        {
            var root = Path.Combine(_root, "COG");
            Write("COG/CogBox.exe", "MZ");
            Write("COG/Gears2/port-tu6/gow2.exe", "MZ");
            var user = Write("COG/Gears2/user/achievements/4D53082D.toml", "[unlocked.1]\nfiletime = 133000000000000000\n");
            var second = Write("COG/Gears2/user-p2/achievements/4D53082D.toml", "[unlocked.2]\n");
            Write("COG/Gears3/port-tu6/readme.txt", "no exe");
            Assert.AreEqual("cogbox", NativeSourceReader.Detect(root));
            Assert.AreEqual("cogbox", NativeSourceReader.Detect(Path.Combine(root, "Gears2")));
            var games = NativeSourceReader.CogboxEntries(root, "");
            Assert.AreEqual("gears2", games.Single().Id);
            var profiles = NativeSourceReader.CogboxProfileFiles(Path.Combine(root, "Gears2"), "4D53082D");
            Assert.AreEqual(user, profiles[0]); Assert.AreEqual(second, profiles[1]);
        }

        [TestMethod] public void RecompLauncherListTakesRuntimeNamesForEmptyTitles()
        {
            var data = Path.Combine(_root, "launcher");
            Write("launcher/achievements/store.json", "{\"native\":{\"zelda\":[{\"id\":1,\"title\":\"From the game\",\"description\":\"Runtime text\"}]},\"unlocks\":[]}");
            var list = Write("launcher/achievements/lists/zelda.json", "{\"achievements\":[{\"id\":1,\"title\":\"\"},{\"id\":\"2\",\"title\":\"Second\",\"points\":10}]}");
            Assert.AreEqual(list, NativeSourceReader.RecompLauncherList(data, "zelda"));
            Assert.IsNull(NativeSourceReader.RecompLauncherList(data, "../zelda"));
            var rows = NativeSourceReader.RecompLauncherSchema(data, "zelda", list);
            Assert.AreEqual("From the game", rows[0].Name); Assert.AreEqual("Runtime text", rows[0].Description);
            Assert.AreEqual("Second", rows[1].Name); Assert.AreEqual(10, rows[1].Points);
        }
        [TestMethod] public void RecompLauncherUnlocksSkipTestOnesAndAddTheAccounts()
        {
            var store = JObject.Parse("{\"unlocks\":[{\"game\":\"zelda\",\"id\":1,\"at\":1792512999},{\"game\":\"zelda\",\"id\":1,\"at\":1792512020},{\"game\":\"zelda\",\"id\":2,\"test\":true},{\"game\":\"other\",\"id\":3}],\"mine\":{\"zelda\":{\"unlocks\":[4,{\"id\":5,\"at\":1792512020}]}}}");
            var unlocked = NativeSourceReader.RecompLauncherUnlocks(store, "zelda");
            CollectionAssert.AreEquivalent(new[] { "1", "4", "5" }, unlocked.Keys.ToArray());
            Assert.AreEqual(new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(1792512020), unlocked["1"]);
            Assert.IsNull(unlocked["4"]);
        }

        [TestMethod] public void XliveSteamworksBridgeNamesItsTitleAndReadsXlsaRecords()
        {
            var root = Path.Combine(_root, "Bridge");
            Write("Bridge/xlive.dll", "MZ");
            Write("Bridge/xlive_steamworks.json", "{\"title\":{\"title_id\":\"0x4D5307E6\"},\"storage\":{\"local_dir\":\"saves\"}}");
            var found = NativeXllnReader.Find(root);
            Assert.IsTrue(found.Bridge); Assert.AreEqual("4D5307E6", found.TitleId); Assert.AreEqual(Path.Combine(root, "saves"), found.StorageDir);
            var state = WriteBytes("Bridge/saves/123/xlive/achievements.bin", U32Le(0x41534c58).Concat(U32Le(4)).Concat(U64Le(1792512020)).Concat(U32Le(6)).Concat(U64Le(0)).ToArray());
            CollectionAssert.AreEqual(new[] { state }, NativeXllnReader.BridgeStateFiles(found.StorageDir));
            var unlocked = NativeXllnReader.ParseBridgeState(File.ReadAllBytes(state));
            Assert.IsNotNull(unlocked["4"]); Assert.IsNull(unlocked["6"]);
            Assert.ThrowsException<InvalidDataException>(() => NativeXllnReader.ParseBridgeState(new byte[] { 1, 2, 3, 4, 5 }));
            Write("Off/xlive.dll", "MZ");
            Write("Off/xlive_steamworks.json", "{\"title\":{\"title_id\":1297287142},\"achievements\":{\"local_fallback\":false}}");
            Assert.IsNull(NativeXllnReader.Find(Path.Combine(_root, "Off")));
        }

        [TestMethod] public void ForzaReImaginedReadsItsDataFolderAndXeniaProfiles()
        {
            var home = Path.Combine(_root, "ForzaReImagined");
            Write("ForzaReImagined/runtime/forza.exe", "MZ");
            Directory.CreateDirectory(Path.Combine(home, "xenia-0009000012345678"));
            var match = NativeX360PortTable.Find(home);
            Assert.IsNotNull(match);
            Assert.AreEqual("4D5309C9", match.TitleId);
            CollectionAssert.Contains(match.Saves, Path.Combine(home, "achievements", "4D5309C9.toml"));
            CollectionAssert.Contains(match.Saves, Path.Combine(home, "xenia-0009000012345678", "achievements", "4D5309C9.toml"));
            Assert.AreEqual("x360recomp", NativeSourceReader.Detect(home));
        }
    }
}
