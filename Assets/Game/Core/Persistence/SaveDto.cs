namespace Ship.Persistence
{
    // Explicit DTO codecs (PLAN.md section 7: "Use explicit DTO codecs; never serialize scene objects
    // as authoritative state"). These are plain data holders with no behaviour; WorldStateCodec is the
    // only thing that knows how to convert them to/from live WorldState or bytes.

    public sealed class VesselDto
    {
        public ulong Id;
        public ulong ShipClassDefinitionId;
        public long OrderedAtTick;
    }

    public sealed class ContractDto
    {
        public ulong Id;
        public long AcceptedAtTick;
    }

    public sealed class TerrainBlockDto
    {
        public byte Layer; // TerrainDeltaLayer
        public int DatasetVersion;
        public int RegionId;
        public int Lod;
        public int X;
        public int Y;
        public int BlockX;
        public int BlockY;
        public int Revision;
        public short[] Cells = new short[256];
    }

    /// <summary>Schema-version-independent in-memory representation of a WorldState save. Schema
    /// version 1 predates <see cref="PlaytimeSeconds"/>; version 2 (current) adds it. The field is
    /// always present here - <see cref="WorldStateCodec"/>'s V1 reader fills it with 0, and the V1
    /// -&gt; V2 migration appends an explicit default so old saves decode identically to a fresh
    /// game with zero recorded playtime.</summary>
    public sealed class WorldStateDto
    {
        public long CurrentTick;
        public long CashMinorUnits;
        public VesselDto[] Vessels = System.Array.Empty<VesselDto>();
        public ContractDto[] Contracts = System.Array.Empty<ContractDto>();
        public TerrainBlockDto[] TerrainBlocks = System.Array.Empty<TerrainBlockDto>();
        public long PlaytimeSeconds;
    }
}
