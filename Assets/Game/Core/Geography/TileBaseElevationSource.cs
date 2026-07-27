using System;
using System.Collections.Generic;

namespace Ship.Geography
{
    /// <summary>
    /// <see cref="IBaseElevationSource"/> backed by decoded <see cref="TileAsset"/>s —
    /// the real implementation that seam was written for.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Base elevation is immutable at runtime; only <see cref="TerrainDeltaStore"/>
    /// changes. This class therefore holds decoded tiles and never mutates them, which
    /// also makes it safe to share between the simulation and any presentation code
    /// reading the same terrain.
    /// </para>
    /// <para>
    /// Tiles are keyed by full <see cref="TileAddress"/>, including dataset version and
    /// LOD. Two tiles covering the same ground from different dataset versions are
    /// distinct entries, so a dataset upgrade cannot silently serve mixed vintages
    /// within one session.
    /// </para>
    /// <para>
    /// Streaming is out of scope here. This holds whatever has been handed to it; the
    /// Addressables-driven load/evict policy is M1 work and belongs above this class,
    /// not inside it.
    /// </para>
    /// </remarks>
    public sealed class TileBaseElevationSource : IBaseElevationSource
    {
        private readonly Dictionary<TileAddress, TileAsset> _tiles = new Dictionary<TileAddress, TileAsset>();
        private readonly int _missingTileElevationCm;

        /// <param name="missingTileElevationCm">
        /// Elevation reported for a tile that has not been loaded. Defaults to a deep
        /// value so unloaded ground reads as open water rather than as land a vessel
        /// could run aground on — failing toward "navigable but wrong" instead of
        /// "invisible shoal".
        /// </param>
        public TileBaseElevationSource(int missingTileElevationCm = -100_000)
        {
            _missingTileElevationCm = missingTileElevationCm;
        }

        public int LoadedTileCount => _tiles.Count;

        public void Add(TileAddress address, TileAsset tile)
        {
            if (tile == null) throw new ArgumentNullException(nameof(tile));
            _tiles[address] = tile;
        }

        public bool Remove(TileAddress address) => _tiles.Remove(address);

        public bool Contains(TileAddress address) => _tiles.ContainsKey(address);

        public bool TryGetTile(TileAddress address, out TileAsset? tile) => _tiles.TryGetValue(address, out tile);

        public int GetBaseElevationCm(TileAddress tile, int cellX, int cellY)
        {
            if (!_tiles.TryGetValue(tile, out var asset))
            {
                return _missingTileElevationCm;
            }
            return asset.ElevationCmAt(cellX, cellY);
        }

        /// <summary>
        /// Build the <see cref="TileAddress"/> a decoded tile should be filed under.
        /// </summary>
        /// <remarks>
        /// <see cref="TileAddress"/> carries integer dataset and region ids, while the
        /// binary tile carries strings ("emodnet-dtm2022-r1", "lorient"). Mapping between
        /// them is a project-level registry decision — a region manifest, per PLAN.md
        /// section 4 — so it is required here rather than guessed. Passing the wrong ids
        /// would file tiles under addresses the simulation never queries, and the symptom
        /// would be silently flat terrain rather than an error.
        /// </remarks>
        public static TileAddress AddressOf(TileAsset tile, int datasetVersionId, int regionId)
        {
            if (tile == null) throw new ArgumentNullException(nameof(tile));
            return new TileAddress(datasetVersionId, regionId, tile.Lod, tile.TileX, tile.TileY);
        }
    }
}
