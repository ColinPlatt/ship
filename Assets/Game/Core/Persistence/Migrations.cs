using System.Collections.Generic;
using System.Linq;

namespace Ship.Persistence
{
    /// <summary>One ordered N -&gt; N+1 step in the save migration chain (PLAN.md section 7:
    /// "Migrations are ordered N -> N+1 steps with fixture saves in tests"). Operates on the raw
    /// world.bin bytes rather than a typed DTO so a migration can change the binary layout itself,
    /// not just field values.</summary>
    public interface IWorldBinMigration
    {
        int FromVersion { get; }
        int ToVersion { get; }
        byte[] Apply(byte[] input);
    }

    /// <summary>The one trivial migration required to prove the framework: schema version 1 (no
    /// PlaytimeSeconds field) to version 2 (adds a trailing PlaytimeSeconds int64, defaulted to 0 for
    /// saves that predate playtime tracking).</summary>
    public sealed class AddPlaytimeSecondsMigration : IWorldBinMigration
    {
        public int FromVersion => 1;
        public int ToVersion => 2;

        public byte[] Apply(byte[] input)
        {
            var result = new byte[input.Length + sizeof(long)];
            System.Array.Copy(input, result, input.Length);
            // Trailing 8 bytes already default to 0 (BitConverter.GetBytes(0L) is all zero), which is
            // exactly the desired default PlaytimeSeconds for a save that predates the field.
            return result;
        }
    }

    /// <summary>Chains ordered migrations to carry raw save bytes from an arbitrary starting schema
    /// version up to the current one, failing loudly if a step is missing.</summary>
    public static class WorldBinMigrationRunner
    {
        public static readonly IReadOnlyList<IWorldBinMigration> Default = new IWorldBinMigration[]
        {
            new AddPlaytimeSecondsMigration(),
        };

        public static byte[] Migrate(byte[] bytes, int fromVersion, int toVersion, IReadOnlyList<IWorldBinMigration>? migrations = null)
        {
            migrations ??= Default;

            if (fromVersion == toVersion)
            {
                return bytes;
            }
            if (fromVersion > toVersion)
            {
                throw new SaveMigrationException($"Save schema version {fromVersion} is newer than the supported version {toVersion}. Update the game to load this save.");
            }

            var byFromVersion = migrations.ToDictionary(m => m.FromVersion);
            byte[] current = bytes;
            int version = fromVersion;

            while (version < toVersion)
            {
                if (!byFromVersion.TryGetValue(version, out var step))
                {
                    throw new SaveMigrationException($"No migration registered to carry a save from schema version {version} to {version + 1}.");
                }
                current = step.Apply(current);
                version = step.ToVersion;
            }

            return current;
        }
    }
}
