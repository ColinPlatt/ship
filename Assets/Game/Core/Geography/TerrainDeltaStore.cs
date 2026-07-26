using System;
using System.Collections.Generic;
using System.Linq;
using Ship.Domain;

namespace Ship.Geography
{
    public enum TerrainDeltaLayer : byte
    {
        Scenario = 0,
        Earthworks = 1,
        Sediment = 2,
    }

    /// <summary>
    /// Authoritative terrain-modification store (PLAN.md section 5):
    /// <code>
    /// currentElevation = baseElevation + scenarioDelta + earthworksDelta + sedimentDelta
    /// </code>
    /// Base elevation is immutable and supplied externally via <see cref="IBaseElevationSource"/>.
    /// Each of the three delta layers is stored as sparse 16x16 blocks; a tile/block that has never
    /// been touched contributes exactly zero, so unmodified terrain returns the base elevation
    /// exactly. Save files persist only the touched blocks, never replacement source terrain.
    /// </summary>
    public sealed class TerrainDeltaStore
    {
        private readonly struct BlockKey : IComparable<BlockKey>
        {
            public readonly TileAddress Tile;
            public readonly int BlockX;
            public readonly int BlockY;

            public BlockKey(TileAddress tile, int blockX, int blockY)
            {
                Tile = tile;
                BlockX = blockX;
                BlockY = blockY;
            }

            public int CompareTo(BlockKey other)
            {
                int c = Tile.CompareTo(other.Tile);
                if (c != 0) return c;
                c = BlockX.CompareTo(other.BlockX);
                if (c != 0) return c;
                return BlockY.CompareTo(other.BlockY);
            }
        }

        // Tile is TileSize x TileSize authoritative cells, split into a BlocksPerSide x BlocksPerSide
        // grid of TerrainDeltaBlock.Size x TerrainDeltaBlock.Size blocks.
        public const int TileSize = 256;
        public const int BlocksPerSide = TileSize / TerrainDeltaBlock.Size;

        private readonly Dictionary<TerrainDeltaLayer, Dictionary<BlockKey, TerrainDeltaBlock>> _layers = new()
        {
            [TerrainDeltaLayer.Scenario] = new Dictionary<BlockKey, TerrainDeltaBlock>(),
            [TerrainDeltaLayer.Earthworks] = new Dictionary<BlockKey, TerrainDeltaBlock>(),
            [TerrainDeltaLayer.Sediment] = new Dictionary<BlockKey, TerrainDeltaBlock>(),
        };

        // Per-tile revision: bumped every time any block belonging to that tile changes in any layer.
        private readonly Dictionary<TileAddress, int> _tileRevisions = new();

        public int GetTileRevision(TileAddress tile) => _tileRevisions.TryGetValue(tile, out var r) ? r : 0;

        public ElevationCm GetElevation(IBaseElevationSource baseSource, TileAddress tile, int cellX, int cellY)
        {
            CheckCellBounds(cellX, cellY);
            int baseCm = baseSource.GetBaseElevationCm(tile, cellX, cellY);
            int scenario = GetLayerCell(TerrainDeltaLayer.Scenario, tile, cellX, cellY);
            int earthworks = GetLayerCell(TerrainDeltaLayer.Earthworks, tile, cellX, cellY);
            int sediment = GetLayerCell(TerrainDeltaLayer.Sediment, tile, cellX, cellY);
            checked
            {
                return new ElevationCm(baseCm + scenario + earthworks + sediment);
            }
        }

        public int GetLayerCell(TerrainDeltaLayer layer, TileAddress tile, int cellX, int cellY)
        {
            CheckCellBounds(cellX, cellY);
            var key = ToBlockKey(tile, cellX, cellY, out int localX, out int localY);
            if (_layers[layer].TryGetValue(key, out var block))
            {
                return block.GetCell(localX, localY);
            }
            return 0;
        }

        /// <summary>Applies a single-cell delta patch to one layer, creating the block on first touch.
        /// Returns the new per-tile revision. This is the mechanism "CommitEarthworks"-style commands
        /// use to publish committed delta patches as construction progresses (PLAN.md section 5).</summary>
        public int ApplyDelta(TerrainDeltaLayer layer, TileAddress tile, int cellX, int cellY, short deltaCm)
        {
            CheckCellBounds(cellX, cellY);
            var key = ToBlockKey(tile, cellX, cellY, out int localX, out int localY);
            var layerDict = _layers[layer];
            var existing = layerDict.TryGetValue(key, out var block) ? block : TerrainDeltaBlock.Empty;

            checked
            {
                short current = existing.GetCell(localX, localY);
                short next = (short)(current + deltaCm);
                layerDict[key] = existing.WithCell(localX, localY, next);
            }

            int newRevision = checked(GetTileRevision(tile) + 1);
            _tileRevisions[tile] = newRevision;
            return newRevision;
        }

        /// <summary>Deterministic order-independent fingerprint of every touched block across every
        /// layer, folded in canonical (layer, tile, blockX, blockY) order. Used by StateHash and by
        /// save round-trip tests, so it must be stable regardless of dictionary insertion order.</summary>
        public ulong ComputeFingerprint()
        {
            ulong hash = Fnv1a64.OffsetBasis;
            foreach (var layer in new[] { TerrainDeltaLayer.Scenario, TerrainDeltaLayer.Earthworks, TerrainDeltaLayer.Sediment })
            {
                hash = Fnv1a64.Combine(hash, (byte)layer);
                var ordered = _layers[layer]
                    .OrderBy(kv => kv.Key)
                    .ToList();
                foreach (var (key, block) in ordered)
                {
                    hash = Fnv1a64.Combine(hash, key.Tile.DatasetVersion);
                    hash = Fnv1a64.Combine(hash, key.Tile.RegionId);
                    hash = Fnv1a64.Combine(hash, key.Tile.Lod);
                    hash = Fnv1a64.Combine(hash, key.Tile.X);
                    hash = Fnv1a64.Combine(hash, key.Tile.Y);
                    hash = Fnv1a64.Combine(hash, key.BlockX);
                    hash = Fnv1a64.Combine(hash, key.BlockY);
                    hash = Fnv1a64.Combine(hash, block.Revision);
                    hash = block.FoldInto(hash, Fnv1a64.Combine);
                }
            }
            return hash;
        }

        /// <summary>Enumerates every touched (layer, tile, blockX, blockY, block) in canonical order,
        /// for save serialization. Layer semantics: PLAN.md's save format persists "changed blocks,
        /// not replacement source terrain" - untouched blocks are simply absent here.</summary>
        public IEnumerable<(TerrainDeltaLayer Layer, TileAddress Tile, int BlockX, int BlockY, TerrainDeltaBlock Block)> EnumerateTouchedBlocks()
        {
            foreach (var layer in new[] { TerrainDeltaLayer.Scenario, TerrainDeltaLayer.Earthworks, TerrainDeltaLayer.Sediment })
            {
                foreach (var kv in _layers[layer].OrderBy(kv => kv.Key))
                {
                    yield return (layer, kv.Key.Tile, kv.Key.BlockX, kv.Key.BlockY, kv.Value);
                }
            }
        }

        /// <summary>Restores a touched block exactly as persisted (used by the save codec on load).</summary>
        public void RestoreBlock(TerrainDeltaLayer layer, TileAddress tile, int blockX, int blockY, TerrainDeltaBlock block, int tileRevision)
        {
            var key = new BlockKey(tile, blockX, blockY);
            _layers[layer][key] = block;
            if (!_tileRevisions.TryGetValue(tile, out var existing) || tileRevision > existing)
            {
                _tileRevisions[tile] = tileRevision;
            }
        }

        private static BlockKey ToBlockKey(TileAddress tile, int cellX, int cellY, out int localX, out int localY)
        {
            int blockX = cellX / TerrainDeltaBlock.Size;
            int blockY = cellY / TerrainDeltaBlock.Size;
            localX = cellX % TerrainDeltaBlock.Size;
            localY = cellY % TerrainDeltaBlock.Size;
            return new BlockKey(tile, blockX, blockY);
        }

        private static void CheckCellBounds(int cellX, int cellY)
        {
            if ((uint)cellX >= TileSize || (uint)cellY >= TileSize)
            {
                throw new ArgumentOutOfRangeException(nameof(cellX), $"Cell coordinates must be in [0,{TileSize}).");
            }
        }
    }
}
