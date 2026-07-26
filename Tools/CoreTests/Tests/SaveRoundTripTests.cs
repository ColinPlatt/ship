using System.IO;
using Ship.CoreTests.Framework;
using Ship.Persistence;
using Ship.Simulation;

namespace Ship.CoreTests.Tests
{
    public sealed class SaveRoundTripTests
    {
        [Fact]
        public void Save_Then_Load_ProducesIdenticalStateHash()
        {
            string path = TestFixtures.TempSavePath("roundtrip");
            try
            {
                var original = TestFixtures.BuildPopulatedWorld();
                string hashBefore = StateHash.Compute(original);

                var dto = WorldStateCodec.ToDto(original, playtimeSeconds: 987);
                SaveContainer.Save(path, dto, "campaign-alpha", "region-1", "test-build-0.0.1", nowUnixSeconds: 1_700_000_000, definitionCatalogHash: TestFixtures.BuildCatalog().ContentVersionHash);

                var loaded = SaveContainer.Load(path);
                var reconstructed = WorldStateCodec.FromDto(loaded.World, TestFixtures.BuildCatalog(), TestFixtures.BuildBaseElevation());

                string hashAfter = StateHash.Compute(reconstructed);

                Assert.Equal(hashBefore, hashAfter);
                Assert.Equal(987L, loaded.World.PlaytimeSeconds);
                Assert.Equal(SaveContainer.CurrentSchemaVersion, loaded.Manifest.SchemaVersion);
            }
            finally
            {
                CleanUp(path);
            }
        }

        [Fact]
        public void Save_Then_Load_PreservesDtoFieldsExactly()
        {
            string path = TestFixtures.TempSavePath("dto-fields");
            try
            {
                var world = TestFixtures.BuildPopulatedWorld();
                var dto = WorldStateCodec.ToDto(world, playtimeSeconds: 42);

                SaveContainer.Save(path, dto, "campaign-x", "region-y", "build-9", 1_000, 0);
                var loaded = SaveContainer.Load(path);

                TestFixtures.AssertDtoEqual(dto, loaded.World);
            }
            finally
            {
                CleanUp(path);
            }
        }

        [Fact]
        public void Load_MissingFile_Throws()
        {
            string path = TestFixtures.TempSavePath("missing");
            Assert.Throws<FileNotFoundException>(() => SaveContainer.Load(path));
        }

        [Fact]
        public void Save_RotatesBackups_WithoutLosingLastKnownGoodSave()
        {
            string path = TestFixtures.TempSavePath("backups");
            try
            {
                var world1 = TestFixtures.BuildWorld();
                SaveContainer.Save(path, WorldStateCodec.ToDto(world1, 0), "c", "r", "b1", 1, 0);
                Assert.True(File.Exists(path));

                var world2 = TestFixtures.BuildPopulatedWorld();
                SaveContainer.Save(path, WorldStateCodec.ToDto(world2, 0), "c", "r", "b2", 2, 0);

                Assert.True(File.Exists(path));
                Assert.True(File.Exists(path + ".bak1"));

                // The current save must reflect the most recent write, not the backup.
                var loaded = SaveContainer.Load(path);
                Assert.True(loaded.World.Vessels.Length > 0);
            }
            finally
            {
                CleanUp(path);
                CleanUp(path + ".bak1");
                CleanUp(path + ".bak2");
                CleanUp(path + ".bak3");
            }
        }

        private static void CleanUp(string path)
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }
}
