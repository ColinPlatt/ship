using System;
using Ship.Domain;
using Ship.Geography;

namespace Ship.Navigation
{
    /// <summary>
    /// Level 3 of the navigation hierarchy in PLAN.md section 6: a clearance-aware
    /// local water grid over a single tile. Wraps the authoritative elevation
    /// sources and answers "can this vessel occupy this cell at this tide?".
    /// </summary>
    /// <remarks>
    /// <para>
    /// Scoped to one tile. PLAN.md section 4 sizes the 2x2 km technical prototype at
    /// roughly one 8 m tile, so single-tile scope covers the slice; multi-tile
    /// corridors need an apron-aware variant and are deliberately not attempted here.
    /// </para>
    /// <para>
    /// Lateral clearance is evaluated as a Chebyshev-radius check around each cell:
    /// every cell within <c>ceil(minChannelWidth / 2 / cellSpacing)</c> must itself
    /// have sufficient depth. That is conservative — it demands clearance in all
    /// directions rather than only perpendicular to travel — so it can refuse a
    /// tight but legal passage. It never permits one that is too narrow, which is
    /// the safe direction to err for a first slice.
    /// </para>
    /// </remarks>
    public sealed class NavigationGrid
    {
        /// <summary>Cell spacing of the normal editable core (PLAN.md section 4).</summary>
        public const int DefaultCellSpacingCm = 800;

        public const int Size = TerrainDeltaStore.TileSize;

        private readonly IBaseElevationSource _baseSource;
        private readonly TerrainDeltaStore _deltas;

        public TileAddress Tile { get; }
        public int CellSpacingCm { get; }

        public NavigationGrid(
            IBaseElevationSource baseSource,
            TerrainDeltaStore deltas,
            TileAddress tile,
            int cellSpacingCm = DefaultCellSpacingCm)
        {
            _baseSource = baseSource ?? throw new ArgumentNullException(nameof(baseSource));
            _deltas = deltas ?? throw new ArgumentNullException(nameof(deltas));
            if (cellSpacingCm <= 0) throw new ArgumentOutOfRangeException(nameof(cellSpacingCm));
            Tile = tile;
            CellSpacingCm = cellSpacingCm;
        }

        public static bool InBounds(int cellX, int cellY)
            => cellX >= 0 && cellX < Size && cellY >= 0 && cellY < Size;

        /// <summary>
        /// Current bed elevation, base layer plus all terrain deltas. This is the
        /// value that terrain edits move, so navigation results change with the
        /// tile revision — see <see cref="TerrainRevision"/>.
        /// </summary>
        public ElevationCm BedElevationAt(int cellX, int cellY)
        {
            if (!InBounds(cellX, cellY))
                throw new ArgumentOutOfRangeException(nameof(cellX), $"Cell ({cellX},{cellY}) is outside the tile.");
            return _deltas.GetElevation(_baseSource, Tile, cellX, cellY);
        }

        /// <summary>Terrain revision of the underlying tile; a component of the navigation cache key.</summary>
        public int TerrainRevision => _deltas.GetTileRevision(Tile);

        /// <summary>
        /// Depth check for a single cell, ignoring lateral clearance.
        /// Use <see cref="IsNavigable"/> for the full test.
        /// </summary>
        public bool HasDepth(in NavigationProfile profile, ElevationCm tideLevelCm, int cellX, int cellY)
            => InBounds(cellX, cellY)
               && profile.HasSufficientDepth(tideLevelCm, BedElevationAt(cellX, cellY));

        /// <summary>
        /// How many cells must be clear on every side, beyond the vessel's own cell.
        /// </summary>
        /// <remarks>
        /// The occupied cell already supplies half a cell of width either side of its
        /// centre, so only the channel half-width <em>in excess of</em> that needs
        /// neighbouring cells. A vessel narrower than one cell therefore requires no
        /// neighbours clear and returns zero — a launch does not need 8 m of water
        /// either side to pass down a creek.
        ///
        /// Both divisions round up, so the result never under-states the requirement.
        /// </remarks>
        public int RequiredClearanceCells(in NavigationProfile profile)
        {
            var halfWidthCm = (profile.MinChannelWidthCm + 1) / 2;   // ceil
            var beyondOwnCellCm = halfWidthCm - (CellSpacingCm / 2);
            if (beyondOwnCellCm <= 0) return 0;
            return (beyondOwnCellCm + CellSpacingCm - 1) / CellSpacingCm;   // ceil
        }

        /// <summary>
        /// Full level-3 test: the cell and every cell within the vessel's required
        /// lateral clearance have sufficient depth at this tide level. Cells whose
        /// clearance footprint would leave the tile are refused, because the
        /// neighbouring tile's data is not loaded here.
        /// </summary>
        public bool IsNavigable(in NavigationProfile profile, ElevationCm tideLevelCm, int cellX, int cellY)
        {
            if (!HasDepth(profile, tideLevelCm, cellX, cellY)) return false;

            var radius = RequiredClearanceCells(profile);
            if (radius == 0) return true;

            for (var dy = -radius; dy <= radius; dy++)
            {
                for (var dx = -radius; dx <= radius; dx++)
                {
                    if (dx == 0 && dy == 0) continue;
                    var nx = cellX + dx;
                    var ny = cellY + dy;
                    if (!InBounds(nx, ny)) return false;   // clearance footprint leaves the tile
                    if (!profile.HasSufficientDepth(tideLevelCm, BedElevationAt(nx, ny))) return false;
                }
            }
            return true;
        }
    }
}
