using System.Collections.Generic;

namespace Ship.Persistence
{
    /// <summary>manifest.json contents (PLAN.md section 7). Plain mutable data class so
    /// System.Text.Json (part of the BCL, no external package) can (de)serialize it directly.</summary>
    public sealed class SaveManifest
    {
        public int SchemaVersion { get; set; }
        public string GameBuildVersion { get; set; } = "";
        public string CampaignId { get; set; } = "";
        public string RegionId { get; set; } = "";
        public ulong DefinitionCatalogHash { get; set; }
        public long CreatedAtUnixSeconds { get; set; }
        public long UpdatedAtUnixSeconds { get; set; }
        public long PlaytimeSeconds { get; set; }
        public Dictionary<string, string> EntryChecksumsSha256 { get; set; } = new();
        public Dictionary<string, long> EntrySizes { get; set; } = new();
    }
}
