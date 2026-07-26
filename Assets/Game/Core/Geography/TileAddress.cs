using Ship.Domain;

namespace Ship.Geography
{
    /// <summary>
    /// Tile address per PLAN.md section 4: "Tile address: (datasetVersion, regionId, lod, x, y)".
    /// This is the decomposed addressing tuple Geography uses internally; <see cref="ToTileId"/>
    /// derives the opaque <see cref="TileId"/> used to reference the tile from Domain/Simulation/
    /// Persistence code that must not depend on Geography's addressing scheme.
    /// </summary>
    public readonly record struct TileAddress(int DatasetVersion, int RegionId, int Lod, int X, int Y)
    {
        public TileId ToTileId()
        {
            ulong h = Fnv1a64.OffsetBasis;
            h = Fnv1a64.Combine(h, DatasetVersion);
            h = Fnv1a64.Combine(h, RegionId);
            h = Fnv1a64.Combine(h, Lod);
            h = Fnv1a64.Combine(h, X);
            h = Fnv1a64.Combine(h, Y);
            return new TileId(h);
        }

        /// <summary>Deterministic ordering used everywhere terrain data must be visited in a stable
        /// order (state hashing, save serialization).</summary>
        public int CompareTo(TileAddress other)
        {
            int c = DatasetVersion.CompareTo(other.DatasetVersion);
            if (c != 0) return c;
            c = RegionId.CompareTo(other.RegionId);
            if (c != 0) return c;
            c = Lod.CompareTo(other.Lod);
            if (c != 0) return c;
            c = X.CompareTo(other.X);
            if (c != 0) return c;
            return Y.CompareTo(other.Y);
        }

        public override string ToString() => $"Tile(v{DatasetVersion}/r{RegionId}/lod{Lod}/{X},{Y})";
    }
}
