using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PlayniteAchievements.Providers.Local;

namespace PlayniteAchievements.Tests.Providers
{
    // Recursive fallback search for ports with their own folder layout (#93).
    [TestClass]
    public class NativeDeepScanTests
    {
        private const string PinyonSave = @"source\0.1.1\.local\preview\user\achievements\4D5309C9.toml";
        private string _root;

        [TestInitialize] public void Initialize() { _root = Path.Combine(Path.GetTempPath(), "PlayAchDeepScan-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(_root); NativeDeepScan.CacheFile = null; }
        [TestCleanup] public void Cleanup() { NativeDeepScan.CacheFile = null; Directory.Delete(_root, true); }

        private string Write(string name, string text) { var file = Path.Combine(_root, name); Directory.CreateDirectory(Path.GetDirectoryName(file)); File.WriteAllText(file, text); return file; }
        private string Schema() => Write("defs.json", "[{\"id\":\"3\",\"displayName\":\"Three\"},{\"id\":\"4\",\"displayName\":\"Four\"}]");

        [TestMethod]
        public void FindsANestedRecompUnlockFile()
        {
            var save = Write(PinyonSave, "[unlocked.3]\nfiletime = 133500000000000000\n");
            var result = NativeSourceReader.Read(_root, new NativeSourceConfiguration { Source = "x360recomp", SchemaPath = Schema() }, null);
            Assert.IsTrue(result.Success, result.Message);
            Assert.AreEqual(save, result.Save);
            Assert.IsTrue(result.DeepScan);
            Assert.IsTrue(result.Achievements.Single(a => a.Id == "3").Unlocked);
        }

        [TestMethod]
        public void IgnoresUnrelatedTomlFiles()
        {
            Write(@"source\config\settings.toml", "a = 1\n");
            Write(@"source\Cargo.toml", "[package]\n");
            Assert.AreEqual(0, NativeDeepScan.Find(_root, "x360recomp").Saves.Count);
        }

        [TestMethod]
        public void InspectDetectionIsRememberedForAutomaticDetection()
        {
            Write(PinyonSave, "");
            Assert.IsNull(NativeSourceReader.Detect(_root));
            Assert.AreEqual("x360recomp", NativeDeepScan.Detect(_root));
            Assert.AreEqual("x360recomp", NativeSourceReader.Detect(_root));
        }

        [TestMethod]
        public void PersistsFoundPathsAndSearchesAgainWhenTheFileMoves()
        {
            var cache = Path.Combine(_root, "cache", "native_deep_scan.json");
            NativeDeepScan.CacheFile = cache;
            var first = Write(PinyonSave, "");
            CollectionAssert.AreEqual(new[] { first }, NativeDeepScan.Find(_root, "x360recomp").Saves);
            Assert.IsTrue(File.ReadAllText(cache).Contains("4D5309C9.toml"));

            // A port update moves the file: the cached path is gone, so the folder is walked again.
            File.Delete(first);
            var moved = Write(@"source\0.2.0\user\achievements\4D5309C9.toml", "");
            NativeDeepScan.CacheFile = null; NativeDeepScan.CacheFile = cache; // reload from disk
            CollectionAssert.AreEqual(new[] { moved }, NativeDeepScan.Find(_root, "x360recomp").Saves);
        }

        [TestMethod]
        public void SeveralFoundFilesAskForAnExactChoice()
        {
            Write(PinyonSave, "");
            Write(@"source\0.1.1\.local\release\user\achievements\4D5309C9.toml", "");
            var result = NativeSourceReader.Read(_root, new NativeSourceConfiguration { Source = "x360recomp", SchemaPath = Schema() }, null);
            Assert.IsFalse(result.Success);
            StringAssert.Contains(result.Message, "Several unlock/profile files found");
        }
    }
}
