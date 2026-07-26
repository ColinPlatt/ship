using System;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Ship.CoreTests.Framework;
using Ship.Persistence;

namespace Ship.CoreTests.Tests
{
    public sealed class MigrationTests
    {
        private static WorldStateDto SampleDto() => WorldStateCodec.ToDto(TestFixtures.BuildPopulatedWorld(), playtimeSeconds: 0);

        [Fact]
        public void Migrate_SameVersion_ReturnsInputUnchanged()
        {
            byte[] bytes = { 1, 2, 3 };
            byte[] result = WorldBinMigrationRunner.Migrate(bytes, 2, 2);
            Assert.SequenceEqual(bytes, result);
        }

        [Fact]
        public void Migrate_NewerThanTarget_Throws()
        {
            Assert.Throws<SaveMigrationException>(() => WorldBinMigrationRunner.Migrate(new byte[] { 1 }, 3, 2));
        }

        [Fact]
        public void Migrate_MissingStep_Throws()
        {
            // Default migration set only covers 1 -> 2; asking for 1 -> 3 must fail loudly rather
            // than silently stopping partway.
            Assert.Throws<SaveMigrationException>(() => WorldBinMigrationRunner.Migrate(new byte[] { 1 }, 1, 3));
        }

        [Fact]
        public void V1ToV2Migration_AppendsDefaultPlaytimeSeconds()
        {
            var dto = SampleDto();
            byte[] v1Bytes = WorldStateCodec.WriteBinaryV1(dto);

            byte[] migrated = WorldBinMigrationRunner.Migrate(v1Bytes, fromVersion: 1, toVersion: 2);
            var decoded = WorldStateCodec.ReadBinaryV2(migrated);

            Assert.Equal(0L, decoded.PlaytimeSeconds);
            Assert.Equal(dto.CurrentTick, decoded.CurrentTick);
            Assert.Equal(dto.CashMinorUnits, decoded.CashMinorUnits);
            TestFixtures.AssertDtoEqual(dto, decoded);
        }

        [Fact]
        public void LegacyV1Save_MigratesTransparentlyThroughSaveContainerLoad()
        {
            string path = TestFixtures.TempSavePath("legacy-v1");
            try
            {
                var dto = SampleDto();
                WriteLegacyV1Save(path, dto, "legacy-campaign", "legacy-region");

                var loaded = SaveContainer.Load(path);

                Assert.Equal(SaveContainer.CurrentSchemaVersion, loaded.Manifest.SchemaVersion);
                Assert.Equal(0L, loaded.World.PlaytimeSeconds);
                TestFixtures.AssertDtoEqual(dto, loaded.World);
            }
            finally
            {
                if (File.Exists(path)) File.Delete(path);
            }
        }

        /// <summary>Hand-builds a schema-version-1 .ship file (world.bin written with the pre-playtime
        /// binary layout) to act as a fixture for an old save, exactly as PLAN.md section 7 requires:
        /// "Migrations are ordered N -> N+1 steps with fixture saves in tests."</summary>
        private static void WriteLegacyV1Save(string path, WorldStateDto dto, string campaignId, string regionId)
        {
            byte[] worldBytes = WorldStateCodec.WriteBinaryV1(dto);
            byte[] campaignBytes = System.Text.Encoding.UTF8.GetBytes($"{campaignId}\n{regionId}\n");

            var manifest = new SaveManifest
            {
                SchemaVersion = 1,
                GameBuildVersion = "legacy-build-0.9",
                CampaignId = campaignId,
                RegionId = regionId,
                CreatedAtUnixSeconds = 0,
                UpdatedAtUnixSeconds = 0,
                PlaytimeSeconds = 0,
            };
            manifest.EntryChecksumsSha256["world.bin"] = Convert.ToHexString(SHA256.HashData(worldBytes));
            manifest.EntrySizes["world.bin"] = worldBytes.Length;
            manifest.EntryChecksumsSha256["campaign.bin"] = Convert.ToHexString(SHA256.HashData(campaignBytes));
            manifest.EntrySizes["campaign.bin"] = campaignBytes.Length;

            byte[] manifestBytes = JsonSerializer.SerializeToUtf8Bytes(manifest, new JsonSerializerOptions { WriteIndented = true });

            using var stream = new FileStream(path, FileMode.Create, FileAccess.Write);
            using var zip = new ZipArchive(stream, ZipArchiveMode.Create);
            WriteEntry(zip, "manifest.json", manifestBytes);
            WriteEntry(zip, "campaign.bin", campaignBytes);
            WriteEntry(zip, "world.bin", worldBytes);
        }

        private static void WriteEntry(ZipArchive zip, string name, byte[] bytes)
        {
            var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
            using var entryStream = entry.Open();
            entryStream.Write(bytes, 0, bytes.Length);
        }
    }
}
