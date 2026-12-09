using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PlayniteAchievements.Services.Database;
using PlayniteAchievements.Services.Database.Rows;
using SqlNado;

namespace PlayniteAchievements.Tests.SqlNado
{
    /// <summary>
    /// A Local save keeps earned rows unlocked, then recounts them into
    /// UserGameProgress.AchievementsUnlocked. The recount once bound its id as
    /// ExecuteScalar's default value and stored 0 for every Local game.
    /// </summary>
    [TestClass]
    public class LocalUnlockedCountTests
    {
        [TestMethod]
        public void Recount_StoresTheNumberOfUnlockedRows()
        {
            WithSeededDatabase((db, path, dir) =>
            {
                var count = SqlNadoCacheBehavior.SyncUnlockedCountFromRows(db, 1L);

                Assert.AreEqual(2L, count);
                Assert.AreEqual(2L, StoredCount(db, 1L));
                Assert.AreEqual(0L, StoredCount(db, 2L), "another game's row is left alone");
            });
        }

        [TestMethod]
        public void StartupRepair_RecountsLocalRowsOnce_AndLeavesOtherProvidersAlone()
        {
            WithSeededDatabase((db, path, dir) =>
            {
                db.ExecuteNonQuery("DELETE FROM CacheMetadata WHERE Key = ?;", SqlNadoSchemaManager.LocalUnlockedCountRepairKey);

                new SqlNadoSchemaManager(null, path, dir).EnsureSchema(db);

                Assert.AreEqual(2L, StoredCount(db, 1L), "the Local row is repaired");
                Assert.AreEqual(0L, StoredCount(db, 2L), "the Steam row is not touched");
                Assert.IsTrue(db.Load<CacheMetadataRow>(
                    "SELECT Key, Value FROM CacheMetadata WHERE Key = ?;",
                    SqlNadoSchemaManager.LocalUnlockedCountRepairKey).Any());

                db.ExecuteNonQuery("UPDATE UserGameProgress SET AchievementsUnlocked = 0 WHERE Id = 1;");
                new SqlNadoSchemaManager(null, path, dir).EnsureSchema(db);
                Assert.AreEqual(0L, StoredCount(db, 1L), "the repair runs only once");
            });
        }

        private static long StoredCount(SQLiteDatabase db, long progressId)
        {
            return db.ExecuteScalar<long>(
                "SELECT AchievementsUnlocked FROM UserGameProgress WHERE Id = ?;",
                new object[] { progressId });
        }

        private static void WithSeededDatabase(Action<SQLiteDatabase, string, string> test)
        {
            var dir = Path.Combine(Path.GetTempPath(), "playach-localcount-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, SqlNadoSchemaManager.DatabaseFileName);
            try
            {
                using (var db = new SQLiteDatabase(
                    path,
                    SQLiteOpenOptions.SQLITE_OPEN_READWRITE | SQLiteOpenOptions.SQLITE_OPEN_CREATE | SQLiteOpenOptions.SQLITE_OPEN_FULLMUTEX))
                {
                    new SqlNadoSchemaManager(null, path, dir).EnsureSchema(db);
                    db.ExecuteNonQuery(@"INSERT INTO Users (Id, ProviderKey, ExternalUserId, IsCurrentUser, CreatedUtc, UpdatedUtc)
                        VALUES (1, 'Local', 'me', 1, '', '');");
                    db.ExecuteNonQuery(@"INSERT INTO Games (Id, ProviderKey, PlayniteGameId, FirstSeenUtc, LastUpdatedUtc)
                        VALUES (1, 'Local', 'local-game', '', ''), (2, 'Steam', 'steam-game', '', '');");
                    // Both rows hold the bad stored count of 0.
                    db.ExecuteNonQuery(@"INSERT INTO UserGameProgress (Id, UserId, GameId, CacheKey, HasAchievements, AchievementsUnlocked, TotalAchievements, LastUpdatedUtc, CreatedUtc, UpdatedUtc)
                        VALUES (1, 1, 1, 'local-game', 1, 0, 3, '', '', ''), (2, 1, 2, 'steam-game', 1, 0, 1, '', '', '');");
                    db.ExecuteNonQuery(@"INSERT INTO PlatformDefinitions (Id, GameId, ApiName, CreatedUtc, UpdatedUtc)
                        VALUES (10, 1, 'a', '', ''), (11, 1, 'b', '', ''), (12, 1, 'c', '', ''), (20, 2, 's', '', '');");
                    db.ExecuteNonQuery(@"INSERT INTO UserAchievements (UserGameProgressId, AchievementDefinitionId, Unlocked, LastUpdatedUtc, CreatedUtc)
                        VALUES (1, 10, 1, '', ''), (1, 11, 1, '', ''), (1, 12, 0, '', ''), (2, 20, 1, '', '');");
                    test(db, path, dir);
                }
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch (IOException) { }
            }
        }
    }
}
