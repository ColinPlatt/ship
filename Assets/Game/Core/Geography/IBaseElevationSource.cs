namespace Ship.Geography
{
    /// <summary>
    /// Read-only access to the immutable base elevation layer decoded from the offline GIS pipeline's
    /// tile asset (PLAN.md section 4). Base elevation never changes at runtime; only the delta layers
    /// in <see cref="TerrainDeltaStore"/> do. The full tile-decoding/streaming pipeline is out of
    /// scope for M0; this interface is the seam M1 plugs a real Addressable-tile-backed
    /// implementation into.
    /// </summary>
    public interface IBaseElevationSource
    {
        int GetBaseElevationCm(TileAddress tile, int cellX, int cellY);
    }

    /// <summary>Minimal in-memory implementation: a flat base elevation with optional explicit
    /// overrides, sufficient for M0 tests and as a placeholder authoritative source.</summary>
    public sealed class InMemoryBaseElevationSource : IBaseElevationSource
    {
        private readonly int _flatElevationCm;
        private readonly System.Collections.Generic.Dictionary<(TileAddress, int, int), int> _overrides = new();

        public InMemoryBaseElevationSource(int flatElevationCm = 0)
        {
            _flatElevationCm = flatElevationCm;
        }

        public void SetOverride(TileAddress tile, int cellX, int cellY, int elevationCm)
        {
            _overrides[(tile, cellX, cellY)] = elevationCm;
        }

        public int GetBaseElevationCm(TileAddress tile, int cellX, int cellY)
        {
            return _overrides.TryGetValue((tile, cellX, cellY), out var v) ? v : _flatElevationCm;
        }
    }
}
