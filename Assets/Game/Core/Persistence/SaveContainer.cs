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
            manifest.EntryChecksumsSha256["world.bin"] = ToHex(Sha256(worldBytes));
            manifest.EntrySizes["world.bin"] = worldBytes.Length;
            manifest.EntryChecksumsSha256["campaign.bin"] = ToHex(Sha256(campaignBytes));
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

            AtomicReplace(tempPath, path);
        }

        /// <summary>
        /// Replace <paramref name="destination"/> with <paramref name="source"/> in a single
        /// filesystem operation.
        /// </summary>
        /// <remarks>
        /// The three-argument <c>File.Move(source, dest, overwrite)</c> is .NET Core 3.0+ and
        /// absent from the netstandard2.1 profile Unity compiles against (ADR-0003).
        ///
        /// The obvious substitute — delete the destination, then move — is NOT equivalent and
        /// must not be used here. It opens a window in which no save exists at the target path
        /// at all, which is precisely the failure this class is built to prevent: "Save
        /// interruption never destroys the last known-good save" (PLAN.md section 7).
        ///
        /// <c>File.Replace</c> is available in netstandard2.1 and performs the replacement
        /// atomically, preserving that guarantee. It requires the destination to already exist,
        /// so a first-ever save falls through to a plain <c>File.Move</c> — also atomic, since
        /// there is nothing to overwrite.
        /// </remarks>
        private static void AtomicReplace(string source, string destination)
        {
            if (File.Exists(destination))
            {
                File.Replace(source, destination, destinationBackupFileName: null);
            }
            else
            {
                File.Move(source, destination);
            }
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
            string actualHex = ToHex(Sha256(bytes));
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

        // SHA256.HashData and Convert.ToHexString are .NET 5+ and absent from the
        // netstandard2.1 profile Unity compiles against (ADR-0003). These two helpers
        // are the portable equivalents and produce byte-identical results, so
        // checksums written before this change still validate.

        private static byte[] Sha256(byte[] bytes)
        {
            using (var sha = SHA256.Create())
            {
                return sha.ComputeHash(bytes);
            }
        }

        private static string ToHex(byte[] bytes)
        {
            const string Digits = "0123456789ABCDEF";
            var chars = new char[bytes.Length * 2];
            for (var i = 0; i < bytes.Length; i++)
            {
                chars[i * 2] = Digits[bytes[i] >> 4];
                chars[(i * 2) + 1] = Digits[bytes[i] & 0xF];
            }
            return new string(chars);
        }
    }
}
