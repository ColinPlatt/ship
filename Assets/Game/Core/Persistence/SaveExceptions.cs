using System;

namespace Ship.Persistence
{
    /// <summary>Thrown when a save's DTO references ids/hashes that don't resolve against the live
    /// DefinitionCatalog, or otherwise fails structural validation before being turned into live
    /// state (PLAN.md section 7: "Load into DTOs, validate all IDs/hashes/ranges, migrate, then
    /// construct live state").</summary>
    public sealed class SaveValidationException : Exception
    {
        public SaveValidationException(string message) : base(message) { }
    }

    /// <summary>Thrown when a save entry's actual SHA-256 does not match the checksum recorded in
    /// manifest.json.</summary>
    public sealed class SaveCorruptionException : Exception
    {
        public string EntryName { get; }

        public SaveCorruptionException(string entryName, string message) : base(message)
        {
            EntryName = entryName;
        }
    }

    /// <summary>Thrown when no ordered chain of migrations connects a save's schema version to the
    /// current schema version.</summary>
    public sealed class SaveMigrationException : Exception
    {
        public SaveMigrationException(string message) : base(message) { }
    }
}
