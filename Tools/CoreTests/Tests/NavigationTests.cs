using System;
using System.Collections.Generic;
using System.Linq;
using Ship.CoreTests.Framework;
using Ship.Domain;
using Ship.Geography;
using Ship.Navigation;

namespace Ship.CoreTests.Tests
{
    public sealed class NavigationTests
    {
        private static readonly TileAddress Tile = new(DatasetVersion: 1, RegionId: 7, Lod: 0, X: 3, Y: 4);

        /// <summary>Draught 5 m, UKC 1 m, squat 0.5 m => safe depth 6.5 m. Beam 30 m, no lateral
        /// clearance requirement beyond the beam, so clearance radius is 2 cells at 8 m spacing.</summary>
        private static NavigationProfile Coaster(int minChannelWidthCm = 3_000) => new(
            draughtCm: new ElevationCm(500),
            underKeelClearanceCm: new ElevationCm(100),
            squatAllowanceCm: new ElevationCm(50),
            beamCm: 3_000,
            lengthCm: 12_000,
            minChannelWidthCm: minChannelWidthCm,
            turningRadiusCm: 30_000);

        /// <summary>Beam 12 m in a 16 m channel: 8 m half-width, 4 m beyond the own
        /// cell, so exactly one cell of clearance at 8 m spacing.</summary>
        private static NavigationProfile Barge() => new(
            draughtCm: new ElevationCm(300),
            underKeelClearanceCm: new ElevationCm(50),
            squatAllowanceCm: new ElevationCm(0),
            beamCm: 1_200,
            lengthCm: 6_000,
            minChannelWidthCm: 1_600,
            turningRadiusCm: 10_000);

        /// <summary>Profile narrower than one cell, so its clearance radius is zero.</summary>
        private static NavigationProfile Launch() => new(
            draughtCm: new ElevationCm(100),
            underKeelClearanceCm: new ElevationCm(20),
            squatAllowanceCm: new ElevationCm(0),
            beamCm: 400,
            lengthCm: 1_500,
            minChannelWidthCm: 400,
            turningRadiusCm: 2_000);

        private static (NavigationGrid Grid, InMemoryBaseElevationSource Base, TerrainDeltaStore Deltas)
            BuildGrid(int flatBedCm)
        {
            var baseSource = new InMemoryBaseElevationSource(flatElevationCm: flatBedCm);
            var deltas = new TerrainDeltaStore();
            return (new NavigationGrid(baseSource, deltas, Tile), baseSource, deltas);
        }

        // ---- depth rule (PLAN.md section 6) ---------------------------------

        [Fact]
        public void SafeDepth_IsDraughtPlusClearancePlusSquat()
        {
            var p = Coaster();
            Assert.Equal(650, p.SafeDepthCm.Centimetres);
        }

        [Fact]
        public void AvailableDepth_IsTideMinusBed()
        {
            // Bed 8 m below datum, tide 1 m above => 9 m of water.
            var available = NavigationProfile.AvailableDepth(new ElevationCm(100), new ElevationCm(-800));
            Assert.Equal(900, available.Centimetres);
        }

        [Fact]
        public void AvailableDepth_IsNegativeOverDryLand()
        {
            var available = NavigationProfile.AvailableDepth(new ElevationCm(0), new ElevationCm(250));
            Assert.Equal(-250, available.Centimetres);
        }

        [Fact]
        public void HasSufficientDepth_IsExactAtTheBoundary()
        {
            var p = Coaster();                       // safe depth 650
            var tide = new ElevationCm(0);
            Assert.True(p.HasSufficientDepth(tide, new ElevationCm(-650)), "exactly 650 cm of water must pass");
            Assert.False(p.HasSufficientDepth(tide, new ElevationCm(-649)), "649 cm must fail");
        }

        [Fact]
        public void Profile_RejectsChannelNarrowerThanBeam()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new NavigationProfile(
                draughtCm: new ElevationCm(500),
                underKeelClearanceCm: new ElevationCm(100),
                squatAllowanceCm: new ElevationCm(50),
                beamCm: 3_000,
                lengthCm: 12_000,
                minChannelWidthCm: 2_999,
                turningRadiusCm: 30_000));
        }

        // ---- discrete tide model (PLAN.md section 6) -------------------------

        private static DiscreteTideModel TwoBandTide() => new(new[]
        {
            new TideBand(DurationTicks: 100, WaterLevelCm: new ElevationCm(0), IsTransitWindow: false),   // low
            new TideBand(DurationTicks: 100, WaterLevelCm: new ElevationCm(400), IsTransitWindow: true),  // high
        });

        [Fact]
        public void TideModel_SelectsBandByPhase()
        {
            var tide = TwoBandTide();
            Assert.Equal(200L, tide.CycleTicks);
            Assert.Equal(0, tide.BandIndexAt(new SimTick(0)));
            Assert.Equal(0, tide.BandIndexAt(new SimTick(99)));
            Assert.Equal(1, tide.BandIndexAt(new SimTick(100)));
            Assert.Equal(1, tide.BandIndexAt(new SimTick(199)));
            Assert.Equal(0, tide.BandIndexAt(new SimTick(200)), "cycle must wrap");
        }

        [Fact]
        public void TideModel_WrapsNegativeTicksByFlooring()
        {
            // C# % is truncated toward zero; a naive implementation returns band 0 here.
            // Tick -1 is the last tick of the preceding cycle, which is band 1.
            var tide = TwoBandTide();
            Assert.Equal(1, tide.BandIndexAt(new SimTick(-1)));
            Assert.Equal(1, tide.BandIndexAt(new SimTick(-100)));
            Assert.Equal(0, tide.BandIndexAt(new SimTick(-200)));
        }

        [Fact]
        public void TideModel_LevelAndWindowFollowTheBand()
        {
            var tide = TwoBandTide();
            Assert.Equal(0, tide.LevelAt(new SimTick(50)).Centimetres);
            Assert.False(tide.IsTransitWindowOpen(new SimTick(50)));
            Assert.Equal(400, tide.LevelAt(new SimTick(150)).Centimetres);
            Assert.True(tide.IsTransitWindowOpen(new SimTick(150)));
        }

        [Fact]
        public void TideModel_NextWindowOpening_FindsTheNextHighBand()
        {
            var tide = TwoBandTide();
            Assert.Equal(new SimTick(100), tide.NextWindowOpening(new SimTick(0))!.Value);
            Assert.Equal(new SimTick(150), tide.NextWindowOpening(new SimTick(150))!.Value, "already open");
            Assert.Equal(new SimTick(300), tide.NextWindowOpening(new SimTick(250))!.Value);
        }

        [Fact]
        public void TideModel_NextWindowOpening_IsNullWhenNoBandIsAWindow()
        {
            var tide = new DiscreteTideModel(new[]
            {
                new TideBand(50, new ElevationCm(0), false),
                new TideBand(50, new ElevationCm(10), false),
            });
            Assert.True(tide.NextWindowOpening(new SimTick(0)) is null);
        }

        [Fact]
        public void TideModel_RejectsEmptyAndNonPositiveBands()
        {
            Assert.Throws<ArgumentException>(() => new DiscreteTideModel(Array.Empty<TideBand>()));
            Assert.Throws<ArgumentOutOfRangeException>(() => new DiscreteTideModel(new[]
            {
                new TideBand(0, new ElevationCm(0), false),
            }));
        }

        // ---- grid clearance --------------------------------------------------

        [Fact]
        public void ClearanceRadius_DiscountsTheVesselsOwnCell()
        {
            var (grid, _, _) = BuildGrid(-2_000);
            // 30 m channel => 15 m half-width, less the 4 m the own cell provides
            // => 11 m beyond => 11/8 = 1.375 => 2 cells.
            Assert.Equal(2, grid.RequiredClearanceCells(Coaster()));
            // 4 m channel => 2 m half-width, entirely inside the own cell's 4 m
            // => no neighbouring cells required.
            Assert.Equal(0, grid.RequiredClearanceCells(Launch()));
            // 16 m channel => 8 m half-width, 4 m beyond => exactly 1 cell.
            Assert.Equal(1, grid.RequiredClearanceCells(Barge()));
        }

        [Fact]
        public void ClearanceRadius_NeverUnderStatesTheRequirement()
        {
            // Rounding must always favour safety: own half-cell plus the granted
            // cells must cover at least the requested half-width, at every boundary.
            var (grid, _, _) = BuildGrid(-2_000);
            foreach (var width in new[] { 1, 2, 799, 800, 801, 1_599, 1_600, 1_601, 3_000, 9_999 })
            {
                var p = new NavigationProfile(
                    draughtCm: new ElevationCm(100),
                    underKeelClearanceCm: new ElevationCm(0),
                    squatAllowanceCm: new ElevationCm(0),
                    beamCm: width,
                    lengthCm: 1_000,
                    minChannelWidthCm: width,
                    turningRadiusCm: 1_000);

                var grantedCm = (grid.RequiredClearanceCells(p) * grid.CellSpacingCm)
                                + (grid.CellSpacingCm / 2);
                var requiredCm = (width + 1) / 2;
                Assert.True(grantedCm >= requiredCm,
                    $"width {width} cm: granted {grantedCm} cm < required {requiredCm} cm");
            }
        }

        [Fact]
        public void IsNavigable_RefusesWhenClearanceFootprintLeavesTheTile()
        {
            var (grid, _, _) = BuildGrid(-2_000);   // deep everywhere
            var p = Coaster();                       // radius 2
            var tide = new ElevationCm(0);
            Assert.True(grid.HasDepth(p, tide, 0, 0), "cell itself is deep");
            Assert.False(grid.IsNavigable(p, tide, 0, 0), "footprint would leave the tile");
            Assert.True(grid.IsNavigable(p, tide, 2, 2), "footprint fits");
        }

        [Fact]
        public void IsNavigable_RefusesWhenANeighbourIsTooShallow()
        {
            var (grid, baseSource, _) = BuildGrid(-2_000);
            var p = Barge();                             // radius 1
            var tide = new ElevationCm(0);
            Assert.Equal(1, grid.RequiredClearanceCells(p));
            Assert.True(grid.IsNavigable(p, tide, 10, 10));

            baseSource.SetOverride(Tile, 11, 10, 500);   // shoal directly east
            Assert.True(grid.HasDepth(p, tide, 10, 10), "the cell itself is still deep");
            Assert.False(grid.IsNavigable(p, tide, 10, 10), "but its clearance footprint is not");
        }

        [Fact]
        public void IsNavigable_ChecksOnlyTheOwnCellForSubCellVessels()
        {
            var (grid, baseSource, _) = BuildGrid(-2_000);
            var p = Launch();                        // radius 0
            var tide = new ElevationCm(0);

            baseSource.SetOverride(Tile, 11, 10, 500);   // shoal directly east
            Assert.True(grid.IsNavigable(p, tide, 10, 10),
                "a sub-cell vessel is unaffected by an adjacent shoal");
            Assert.False(grid.IsNavigable(p, tide, 11, 10), "but cannot enter the shoal itself");
        }

        [Fact]
        public void BedElevation_ReflectsTerrainDeltas()
        {
            var (grid, _, deltas) = BuildGrid(-500);
            Assert.Equal(-500, grid.BedElevationAt(20, 20).Centimetres);
            deltas.ApplyDelta(TerrainDeltaLayer.Earthworks, Tile, 20, 20, deltaCm: -300);   // dredge
            Assert.Equal(-800, grid.BedElevationAt(20, 20).Centimetres);
        }

        // ---- pathfinding -----------------------------------------------------

        [Fact]
        public void FindPath_OpenWater_IsOptimalUnderOctileCosts()
        {
            var (grid, _, _) = BuildGrid(-2_000);
            var p = Launch();
            var path = PathFinder.FindPath(grid, p, new ElevationCm(0), new NavCell(10, 10), new NavCell(15, 13));

            Assert.True(path.Success);
            // dx=5, dy=3 => 3 diagonals + 2 orthogonals = 3*14 + 2*10 = 62.
            Assert.Equal(62, path.Cost);
            Assert.Equal(new NavCell(10, 10), path.Cells[0]);
            Assert.Equal(new NavCell(15, 13), path.Cells[^1]);
        }

        [Fact]
        public void FindPath_IsDeterministicAcrossRepeatedRuns()
        {
            // The property that matters most: identical inputs must give an identical
            // corridor every time, or replays and save/load diverge.
            var (grid, baseSource, _) = BuildGrid(-2_000);
            for (var y = 5; y < 25; y++) baseSource.SetOverride(Tile, 18, y, 300);   // wall with a gap
            var p = Launch();
            var tide = new ElevationCm(0);

            var first = PathFinder.FindPath(grid, p, tide, new NavCell(10, 10), new NavCell(25, 20));
            Assert.True(first.Success);

            for (var run = 0; run < 20; run++)
            {
                var again = PathFinder.FindPath(grid, p, tide, new NavCell(10, 10), new NavCell(25, 20));
                Assert.Equal(first.Cost, again.Cost, $"cost diverged on run {run}");
                Assert.Equal(first.Cells.Count, again.Cells.Count, $"length diverged on run {run}");
                Assert.SequenceEqual(first.Cells, again.Cells, $"corridor diverged on run {run}");
            }
        }

        [Fact]
        public void FindPath_PathIsContiguousAndFullyNavigable()
        {
            var (grid, baseSource, _) = BuildGrid(-2_000);
            for (var y = 0; y < 20; y++) baseSource.SetOverride(Tile, 14, y, 300);
            var p = Launch();
            var tide = new ElevationCm(0);
            var path = PathFinder.FindPath(grid, p, tide, new NavCell(5, 5), new NavCell(25, 5));
            Assert.True(path.Success);

            for (var i = 0; i < path.Cells.Count; i++)
            {
                var c = path.Cells[i];
                Assert.True(grid.IsNavigable(p, tide, c.X, c.Y), $"cell {i} ({c.X},{c.Y}) is not navigable");
                if (i == 0) continue;
                var prev = path.Cells[i - 1];
                Assert.True(Math.Abs(c.X - prev.X) <= 1 && Math.Abs(c.Y - prev.Y) <= 1,
                    $"step {i} jumps from ({prev.X},{prev.Y}) to ({c.X},{c.Y})");
            }
        }

        [Fact]
        public void FindPath_DoesNotCutCornersBetweenTouchingShoals()
        {
            // Shoals at (11,10) and (10,11) touch only at the corner between (10,10)
            // and (11,11). A sub-cell vessel clears both cells individually, so only
            // PathFinder's explicit corner-cutting guard stops it scraping through
            // the diagonal gap.
            var (grid, baseSource, _) = BuildGrid(-2_000);
            var p = Launch();                        // radius 0: guard is load-bearing
            var tide = new ElevationCm(0);

            baseSource.SetOverride(Tile, 11, 10, 300);
            baseSource.SetOverride(Tile, 10, 11, 300);

            Assert.True(grid.IsNavigable(p, tide, 10, 10), "start is clear for a sub-cell vessel");
            Assert.True(grid.IsNavigable(p, tide, 11, 11), "goal is clear too");

            var path = PathFinder.FindPath(grid, p, tide, new NavCell(10, 10), new NavCell(11, 11));
            Assert.True(path.Success, "a legal way round the shoals exists");
            Assert.True(path.Cost > PathFinder.DiagonalCost,
                $"cost {path.Cost} must exceed a single diagonal ({PathFinder.DiagonalCost}), "
                + "proving the corner was not cut");
        }

        [Fact]
        public void FindPath_ReportsBlockedEndpointsDistinctlyFromUnreachable()
        {
            var (grid, baseSource, _) = BuildGrid(-2_000);
            var p = Launch();
            var tide = new ElevationCm(0);

            baseSource.SetOverride(Tile, 30, 30, 500);   // goal is dry
            var blocked = PathFinder.FindPath(grid, p, tide, new NavCell(10, 10), new NavCell(30, 30));
            Assert.Equal(PathStatus.EndpointBlocked, blocked.Status);
            Assert.Equal(0, blocked.Cells.Count);
        }

        [Fact]
        public void FindPath_ReportsUnreachableWhenFullyWalledOff()
        {
            var (grid, baseSource, _) = BuildGrid(-2_000);
            var p = Launch();
            var tide = new ElevationCm(0);

            // Ring the goal completely.
            for (var dx = -1; dx <= 1; dx++)
                for (var dy = -1; dy <= 1; dy++)
                    if (dx != 0 || dy != 0)
                        baseSource.SetOverride(Tile, 40 + dx, 40 + dy, 500);

            var path = PathFinder.FindPath(grid, p, tide, new NavCell(10, 10), new NavCell(40, 40));
            // The goal cell itself is deep and this vessel needs no lateral clearance,
            // so the endpoints are fine; it is the surrounding ring that isolates it.
            Assert.Equal(PathStatus.Unreachable, path.Status);
            Assert.True(path.ExpandedCells > 0, "the search must actually have run");
        }

        [Fact]
        public void FindPath_SameCellIsAZeroCostPath()
        {
            var (grid, _, _) = BuildGrid(-2_000);
            var path = PathFinder.FindPath(grid, Launch(), new ElevationCm(0), new NavCell(9, 9), new NavCell(9, 9));
            Assert.True(path.Success);
            Assert.Equal(0, path.Cost);
            Assert.Equal(1, path.Cells.Count);
        }

        [Fact]
        public void FindPath_HonoursTheExpansionLimit()
        {
            var (grid, _, _) = BuildGrid(-2_000);
            var path = PathFinder.FindPath(grid, Launch(), new ElevationCm(0),
                new NavCell(5, 5), new NavCell(200, 200), maxExpansions: 4);
            Assert.Equal(PathStatus.ExpansionLimitReached, path.Status);
        }

        // ---- tide and terrain actually gate navigation ------------------------

        [Fact]
        public void Navigability_ChangesWithTheTide()
        {
            // Bar at -6.0 m. The coaster needs 6.5 m, so it may only cross near high water.
            var (grid, baseSource, _) = BuildGrid(-2_000);
            for (var y = 0; y < NavigationGrid.Size; y++) baseSource.SetOverride(Tile, 20, y, -600);
            var p = Coaster();
            var tide = TwoBandTide();

            var low = PathFinder.FindPath(grid, p, tide.LevelAt(new SimTick(50)), new NavCell(10, 10), new NavCell(30, 10));
            Assert.Equal(PathStatus.Unreachable, low.Status, "6.0 m over the bar is not enough at low water");

            var high = PathFinder.FindPath(grid, p, tide.LevelAt(new SimTick(150)), new NavCell(10, 10), new NavCell(30, 10));
            Assert.True(high.Success, "+4.0 m of tide gives 10.0 m and clears the bar");
        }

        [Fact]
        public void Navigability_ChangesWhenTerrainIsDredged()
        {
            var (grid, baseSource, deltas) = BuildGrid(-2_000);
            for (var y = 0; y < NavigationGrid.Size; y++) baseSource.SetOverride(Tile, 20, y, -600);
            var p = Coaster();
            var tide = new ElevationCm(0);

            Assert.Equal(PathStatus.Unreachable,
                PathFinder.FindPath(grid, p, tide, new NavCell(10, 10), new NavCell(30, 10)).Status);

            var revisionBefore = grid.TerrainRevision;

            // Dredge a channel wide enough for the coaster's 2-cell clearance radius.
            for (var y = 8; y <= 12; y++)
                deltas.ApplyDelta(TerrainDeltaLayer.Earthworks, Tile, 20, y, deltaCm: -300);

            Assert.True(grid.TerrainRevision != revisionBefore,
                "terrain revision must move so cached corridors invalidate");
            Assert.True(PathFinder.FindPath(grid, p, tide, new NavCell(10, 10), new NavCell(30, 10)).Success,
                "the dredged channel should now carry the coaster");
        }

        // ---- heuristic admissibility -----------------------------------------

        [Fact]
        public void OctileHeuristic_NeverExceedsTrueOpenWaterCost()
        {
            // An inadmissible heuristic silently makes A* return non-optimal paths.
            var (grid, _, _) = BuildGrid(-2_000);
            var p = Launch();
            var start = new NavCell(20, 20);

            foreach (var goal in new[]
                     {
                         new NavCell(20, 20), new NavCell(25, 20), new NavCell(20, 27),
                         new NavCell(26, 26), new NavCell(30, 22), new NavCell(14, 17),
                     })
            {
                var actual = PathFinder.FindPath(grid, p, new ElevationCm(0), start, goal);
                Assert.True(actual.Success);
                var h = PathFinder.OctileHeuristic(start, goal);
                Assert.True(h <= actual.Cost,
                    $"heuristic {h} exceeded true cost {actual.Cost} for goal ({goal.X},{goal.Y})");
            }
        }
    }
}
