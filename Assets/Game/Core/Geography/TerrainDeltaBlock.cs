using System;

namespace Ship.Geography
{
    /// <summary>
    /// One sparse 16x16 delta block (PLAN.md section 5: "Delta layers are per-tile sparse 16x16
    /// blocks in integer centimetres"). A 256x256 authoritative tile is divided into a 16x16 grid of
    /// these blocks. The block is immutable once constructed; edits produce a new block via
    /// <see cref="WithCell"/> and increment <see cref="Revision"/>, matching the "changed tile owns a
    /// monotonically increasing revision" rule and the "worker jobs read immutable tile snapshots,
    /// completed revisions are atomically published" dirty-data policy.
    /// </summary>
    public sealed class TerrainDeltaBlock
    {
        public const int Size = 16;

        private readonly short[] _cells; // row-major: index = localY * Size + localX, centimetres

        public int Revision { get; }

        public static readonly TerrainDeltaBlock Empty = new(new short[Size * Size], revision: 0);

        private TerrainDeltaBlock(short[] cells, int revision)
        {
            _cells = cells;
            Revision = revision;
        }

        public short GetCell(int localX, int localY)
        {
            CheckBounds(localX, localY);
            return _cells[(localY * Size) + localX];
        }

        /// <summary>Returns a new block with one cell replaced and the revision incremented by one.</summary>
        public TerrainDeltaBlock WithCell(int localX, int localY, short deltaCm)
        {
            CheckBounds(localX, localY);
            var next = (short[])_cells.Clone();
            next[(localY * Size) + localX] = deltaCm;
            return new TerrainDeltaBlock(next, checked(Revision + 1));
        }

        public bool IsAllZero()
        {
            foreach (var c in _cells)
            {
                if (c != 0) return false;
            }
            return true;
        }

        /// <summary>Folds every cell of this block into a running fingerprint in fixed row-major order,
        /// for deterministic, order-independent state hashing.</summary>
        public ulong FoldInto(ulong hash, Func<ulong, long, ulong> combine)
        {
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    hash = combine(hash, _cells[(y * Size) + x]);
                }
            }
            return hash;
        }

        private static void CheckBounds(int localX, int localY)
        {
            if ((uint)localX >= Size || (uint)localY >= Size)
            {
                throw new ArgumentOutOfRangeException(nameof(localX), $"Block-local coordinates must be in [0,{Size}).");
            }
        }
    }
}
