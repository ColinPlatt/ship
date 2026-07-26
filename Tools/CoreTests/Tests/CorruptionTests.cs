using System.IO;
using System.IO.Compression;
using Ship.CoreTests.Framework;
using Ship.Persistence;

namespace Ship.CoreTests.Tests
{
    public sealed class CorruptionTests
    {
        [Fact]
        public void FlippedByte_InWorldBin_IsDetectedByChecksum()
        {
            string path = TestFixtures.TempSavePath("corrupt-world");
            try
            {
                var world = TestFixtures.BuildPopulatedWorld();
                SaveContainer.Save(path, WorldStateCodec.ToDto(world, 0), "campaign", "region", "build", 1, 0);

                FlipOneByteInEntry(path, "world.bin");

                var ex = Assert.Throws<SaveCorruptionException>(() => SaveContainer.Load(path));
                Assert.Equal("world.bin", ex.EntryName);
            }
            finally
            {
                if (File.Exists(path)) File.Delete(path);
            }
        }

        [Fact]
        public void FlippedByte_InCampaignBin_IsDetectedByChecksum()
        {
            string path = TestFixtures.TempSavePath("corrupt-campaign");
            try
            {
                var world = TestFixtures.BuildWorld();
                SaveContainer.Save(path, WorldStateCodec.ToDto(world, 0), "campaign", "region", "build", 1, 0);

                FlipOneByteInEntry(path, "campaign.bin");

                var ex = Assert.Throws<SaveCorruptionException>(() => SaveContainer.Load(path));
                Assert.Equal("campaign.bin", ex.EntryName);
            }
            finally
            {
                if (File.Exists(path)) File.Delete(path);
            }
        }

        [Fact]
        public void UncorruptedSave_LoadsWithoutThrowing()
        {
            string path = TestFixtures.TempSavePath("clean");
            try
            {
                var world = TestFixtures.BuildPopulatedWorld();
                SaveContainer.Save(path, WorldStateCodec.ToDto(world, 0), "campaign", "region", "build", 1, 0);

                var loaded = SaveContainer.Load(path); // must not throw
                Assert.True(loaded.World.Vessels.Length > 0);
            }
            finally
            {
                if (File.Exists(path)) File.Delete(path);
            }
        }

        /// <summary>Corrupts the decompressed content of one entry, then rewrites it with the same
        /// compression settings so the ZIP container itself stays structurally valid - only the
        /// manifest's recorded SHA-256 should now disagree with the entry, exactly like a single
        /// flipped disk sector inside the world's on-disk data would look.</summary>
        private static void FlipOneByteInEntry(string path, string entryName)
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite);
            using var zip = new ZipArchive(stream, ZipArchiveMode.Update);

            var entry = zip.GetEntry(entryName)!;
            byte[] bytes;
            using (var entryStream = entry.Open())
            using (var buffer = new MemoryStream())
            {
                entryStream.CopyTo(buffer);
                bytes = buffer.ToArray();
            }

            bytes[0] ^= 0xFF;

            entry.Delete();
            var replacement = zip.CreateEntry(entryName, CompressionLevel.Optimal);
            using var writeStream = replacement.Open();
            writeStream.Write(bytes, 0, bytes.Length);
        }
    }
}
