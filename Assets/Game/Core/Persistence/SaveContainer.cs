using System;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace Ship.Persistence
{
    /// <summary>
    /// Reads and writes the portable `.ship` ZIP container (PLAN.md section 7). Entries:
    /// manifest.json, campaign.bin, world.bin (terrain deltas are folded into world.bin for M0;
    /// splitting them into per-tile terrain/&lt;tile-id&gt;.delta entries later does not change the
    /// WorldStateDto shape). Save() writes a temporary sibling, validates it by loading it back,
    /// rotates backups, then atomically replaces the target path - so a crash or interruption during
    /// Save can only ever leave the temp file damaged, never the last known-good save
    /// (PLAN.md section 7: "Save interruption never destroys the last known-good save").
    /// </summary>
    public static class SaveContainer
    {
        public const int CurrentSchemaVersion = 2;
        private const int BackupCount = 3;

        public sealed class LoadResult
        {
            public SaveManifest Manifest = null!;
            public WorldStateDto World = null!;
        }

        public static void Save(
            string path,
            WorldStateDto dto,
            string campaignId,
            string regionId,
            string gameBuildVersion,
            long nowUnixSeconds,
            ulong definitionCatalogHash)
        {
            byte[] worldBytes = WorldStateCodec.WriteBinaryV2(dto);
            byte[] campaignBytes = System.Text.Encoding.UTF8.GetBytes($"{campaignId}\n{regionId}\n");

            var manifest = new SaveManifest
            {
                SchemaVersion = CurrentSchemaVersion,
                GameBuildVersion = gameBuildVersion,
                CampaignId = campaignId,
                RegionId = regionId,
                DefinitionCatalogHash = definitionCatalogHash,
                CreatedAtUnixSeconds = nowUnixSeconds,
                UpdatedAtUnixSeconds = nowUnixSeconds,
                PlaytimeSeconds = dto.PlaytimeSeconds,
            };
            manifest.EntryChecksumsSha256["world.bin"] = ToHex(SHA256.HashData(worldBytes));
            manifest.EntrySizes["world.bin"] = worldBytes.Length;
            manifest.EntryChecksumsSha256["campaign.bin"] = ToHex(SHA256.HashData(campaignBytes));
            manifest.EntrySizes["campaign.bin"] = campaignBytes.Length;

            byte[] manifestBytes = JsonSerializer.SerializeToUtf8Bytes(manifest, new JsonSerializerOptions { WriteIndented = true });

            string tempPath = path + ".tmp";
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }

            using (var stream = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write))
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
            {
                WriteEntry(zip, "manifest.json", manifestBytes);
                WriteEntry(zip, "campaign.bin", campaignBytes);
                WriteEntry(zip, "world.bin", worldBytes);
            }

            // Validate the temp file we just wrote (round-trips checksums and schema) before it is
            // allowed to become the canonical save.
            var validation = Load(tempPath);
            if (validation.Manifest.SchemaVersion != CurrentSchemaVersion)
            {
                File.Delete(tempPath);
                throw new SaveValidationException("Newly written save failed to validate at its own schema version.");
            }

            RotateBackups(path);

            File.Move(tempPath, path, overwrite: true);
        }

        public static LoadResult Load(string path)
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read);
            using var zip = new ZipArchive(stream, ZipArchiveMode.Read);

            byte[] manifestBytes = ReadEntryRaw(zip, "manifest.json");
            SaveManifest? manifest;
            try
            {
                manifest = JsonSerializer.Deserialize<SaveManifest>(manifestBytes);
            }
            catch (JsonException ex)
            {
                throw new SaveCorruptionException("manifest.json", $"manifest.json is not valid JSON: {ex.Message}");
            }
            if (manifest is null)
            {
                throw new SaveValidationException("manifest.json deserialized to null.");
            }

            byte[] worldBytes = ReadEntryChecked(zip, "world.bin", manifest);
            ReadEntryChecked(zip, "campaign.bin", manifest); // validated for corruption; contents unused in M0

            if (manifest.SchemaVersion > CurrentSchemaVersion)
            {
                throw new SaveMigrationException(
                    $"Save schema version {manifest.SchemaVersion} is newer than the version this build supports ({CurrentSchemaVersion}). Update the game to load this save.");
            }
            if (manifest.SchemaVersion < CurrentSchemaVersion)
            {
                worldBytes = WorldBinMigrationRunner.Migrate(worldBytes, manifest.SchemaVersion, CurrentSchemaVersion);
                // The in-memory result now reflects a fully migrated world; a subsequent Save() call
                // naturally persists SchemaVersion = CurrentSchemaVersion to disk.
                manifest.SchemaVersion = CurrentSchemaVersion;
            }

            var dto = WorldStateCodec.ReadBinaryV2(worldBytes);

            return new LoadResult { Manifest = manifest, World = dto };
        }

        private static void WriteEntry(ZipArchive zip, string name, byte[] bytes)
        {
            var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
            using var entryStream = entry.Open();
            entryStream.Write(bytes, 0, bytes.Length);
        }

        private static byte[] ReadEntryRaw(ZipArchive zip, string name)
        {
            var entry = zip.GetEntry(name) ?? throw new SaveValidationException($"Save is missing required entry '{name}'.");
            using var entryStream = entry.Open();
            using var buffer = new MemoryStream();
            entryStream.CopyTo(buffer);
            return buffer.ToArray();
        }

        private static byte[] ReadEntryChecked(ZipArchive zip, string name, SaveManifest manifest)
        {
            byte[] bytes = ReadEntryRaw(zip, name);
            if (!manifest.EntryChecksumsSha256.TryGetValue(name, out var expectedHex))
            {
                throw new SaveValidationException($"manifest.json has no checksum recorded for entry '{name}'.");
            }
            string actualHex = ToHex(SHA256.HashData(bytes));
            if (!string.Equals(actualHex, expectedHex, StringComparison.OrdinalIgnoreCase))
            {
                throw new SaveCorruptionException(name, $"Entry '{name}' failed SHA-256 checksum validation (expected {expectedHex}, computed {actualHex}). The save is corrupt.");
            }
            return bytes;
        }

        private static void RotateBackups(string path)
        {
            if (!File.Exists(path))
            {
                return;
            }

            string BackupPath(int n) => $"{path}.bak{n}";

            string oldest = BackupPath(BackupCount);
            if (File.Exists(oldest))
            {
                File.Delete(oldest);
            }
            for (int i = BackupCount - 1; i >= 1; i--)
            {
                string src = BackupPath(i);
                if (File.Exists(src))
                {
                    File.Move(src, BackupPath(i + 1));
                }
            }
            File.Copy(path, BackupPath(1), overwrite: true);
        }

        private static string ToHex(byte[] bytes) => Convert.ToHexString(bytes);
    }
}
