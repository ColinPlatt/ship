using System;
using Ship.CoreTests.Framework;
using Ship.Domain;
using Ship.Geography;
using Ship.Navigation;

namespace Ship.CoreTests.Tests
{
    public sealed class NavigationCacheTests
    {
        private static readonly TileAddress Tile = new(DatasetVersion: 1, RegionId: 7, Lod: 0, X: 3, Y: 4);

        private static NavigationProfile Launch() => new(
            draughtCm: new ElevationCm(100),
            underKeelClearanceCm: new ElevationCm(20),
            squatAllowanceCm: new ElevationCm(0),
            beamCm: 400,
            lengthCm: 1_500,
            minChannelWidthCm: 400,
            turningRadiusCm: 2_000);

        private static NavigationProfile DeeperLaunch() => new(
            draughtCm: new ElevationCm(900),
            underKeelClearanceCm: new ElevationCm(20),
            squatAllowanceCm: new ElevationCm(0),
            beamCm: 400,
            lengthCm: 1_500,
            minChannelWidthCm: 400,
            turningRadiusCm: 2_000);

        private static NavigationCacheKey Key(
            NavigationProfile profile,
            int tideBand = 0,
            int terrainRevision = 0,
            int restrictionRevision = 0)
            => new(profile, tideBand, terrainRevision, restrictionRevision,
                   new NavCell(10, 10), new NavCell(20, 15));

        [Fact]
        public void GetOrCompute_ComputesOnceThenHits()
        {
            var cache = new NavigationCache();
            var computed = 0;
            NavigationPath Compute()
            {
                computed++;
                return TrivialPath();
            }

            var key = Key(Launch());
            cache.GetOrCompute(key, Compute);
            cache.GetOrCompute(key, Compute);
            cache.GetOrCompute(key, Compute);

            Assert.Equal(1, computed, "only the first call may compute");
            Assert.Equal(2, cache.Hits);
            Assert.Equal(1, cache.Misses);
        }

        [Fact]
        public void GetOrCompute_ReturnsTheSamePathOnAHit()
        {
            var (grid, _, _) = BuildGrid(-2_000);
            var cache = new NavigationCache();
            var p = Launch();
            var key = Key(p);

            NavigationPath Compute() => PathFinder.FindPath(
                grid, p, new ElevationCm(0), key.Start, key.Goal);

            var first = cache.GetOrCompute(key, Compute);
            var second = cache.GetOrCompute(key, Compute);

            Assert.True(ReferenceEquals(first, second), "a hit must return the stored instance");
            Assert.SequenceEqual(first.Cells, second.Cells);
            Assert.Equal(first.Cost, second.Cost);
        }

        [Fact]
        public void DifferentProfile_IsADifferentEntry()
        {
            var cache = new NavigationCache();
            cache.GetOrCompute(Key(Launch()), () => TrivialPath());
            cache.GetOrCompute(Key(DeeperLaunch()), () => TrivialPath());
            Assert.Equal(2, cache.Misses, "a deeper draught can change the answer");
            Assert.Equal(2, cache.Count);
        }

        [Fact]
        public void DifferentTideBand_IsADifferentEntry()
        {
            var cache = new NavigationCache();
            var p = Launch();
            cache.GetOrCompute(Key(p, tideBand: 0), () => TrivialPath());
            cache.GetOrCompute(Key(p, tideBand: 1), () => TrivialPath());
            Assert.Equal(2, cache.Misses);
        }

        [Fact]
        public void DifferentTerrainRevision_IsADifferentEntry()
        {
            var cache = new NavigationCache();
            var p = Launch();
            cache.GetOrCompute(Key(p, terrainRevision: 0), () => TrivialPath());
            cache.GetOrCompute(Key(p, terrainRevision: 1), () => TrivialPath());
            Assert.Equal(2, cache.Misses);
        }

        [Fact]
        public void DifferentRestrictionRevision_IsADifferentEntry()
        {
            var cache = new NavigationCache();
            var p = Launch();
            cache.GetOrCompute(Key(p, restrictionRevision: 0), () => TrivialPath());
            cache.GetOrCompute(Key(p, restrictionRevision: 1), () => TrivialPath());
            Assert.Equal(2, cache.Misses);
        }

        [Fact]
        public void InvalidateTerrain_DropsOnlyStaleEntries()
        {
            var cache = new NavigationCache();
            var p = Launch();
            cache.GetOrCompute(Key(p, terrainRevision: 1), () => TrivialPath());
            cache.GetOrCompute(Key(p, terrainRevision: 2), () => TrivialPath());
            cache.GetOrCompute(Key(p, terrainRevision: 3), () => TrivialPath());
            Assert.Equal(3, cache.Count);

            var removed = cache.InvalidateTerrainRevisionsBelow(3);
            Assert.Equal(2, removed);
            Assert.Equal(1, cache.Count);
            Assert.True(cache.TryPeek(Key(p, terrainRevision: 3), out _), "current revision survives");
            Assert.False(cache.TryPeek(Key(p, terrainRevision: 2), out _), "superseded revision is gone");
        }

        [Fact]
        public void InvalidateRestrictions_DropsOnlyStaleEntries()
        {
            var cache = new NavigationCache();
            var p = Launch();
            cache.GetOrCompute(Key(p, restrictionRevision: 1), () => TrivialPath());
            cache.GetOrCompute(Key(p, restrictionRevision: 5), () => TrivialPath());
            Assert.Equal(1, cache.InvalidateRestrictionRevisionsBelow(5));
            Assert.Equal(1, cache.Count);
        }

        [Fact]
        public void StaleCorridorIsNeverServedAfterADredge()
        {
            // The property the whole cache exists to not violate.
            var (grid, baseSource, deltas) = BuildGrid(-2_000);
            for (var y = 0; y < NavigationGrid.Size; y++) baseSource.SetOverride(Tile, 20, y, 500);
            var p = Launch();
            var tide = new ElevationCm(0);
            var cache = new NavigationCache();

            NavigationCacheKey KeyNow() => new(p, 0, grid.TerrainRevision, 0,
                                               new NavCell(10, 10), new NavCell(30, 10));

            var before = cache.GetOrCompute(KeyNow(),
                () => PathFinder.FindPath(grid, p, tide, new NavCell(10, 10), new NavCell(30, 10)));
            Assert.Equal(PathStatus.Unreachable, before.Status, "the wall blocks it");

            deltas.ApplyDelta(TerrainDeltaLayer.Earthworks, Tile, 20, 10, deltaCm: -1_000);
            cache.InvalidateTerrainRevisionsBelow(grid.TerrainRevision);

            var after = cache.GetOrCompute(KeyNow(),
                () => PathFinder.FindPath(grid, p, tide, new NavCell(10, 10), new NavCell(30, 10)));
            Assert.True(after.Success, "the dredged gap must be seen, not the cached 'unreachable'");
        }

        [Fact]
        public void Eviction_IsLeastRecentlyUsedAndBounded()
        {
            var cache = new NavigationCache(capacity: 3);
            var p = Launch();

            cache.GetOrCompute(Key(p, tideBand: 1), () => TrivialPath());
            cache.GetOrCompute(Key(p, tideBand: 2), () => TrivialPath());
            cache.GetOrCompute(Key(p, tideBand: 3), () => TrivialPath());

            // Touch 1 so that 2 becomes the least recently used.
            cache.GetOrCompute(Key(p, tideBand: 1), () => TrivialPath());

            cache.GetOrCompute(Key(p, tideBand: 4), () => TrivialPath());

            Assert.Equal(3, cache.Count, "capacity must hold");
            Assert.Equal(1, cache.Evictions);
            Assert.False(cache.TryPeek(Key(p, tideBand: 2), out _), "band 2 was least recently used");
            Assert.True(cache.TryPeek(Key(p, tideBand: 1), out _));
            Assert.True(cache.TryPeek(Key(p, tideBand: 4), out _));
        }

        [Fact]
        public void Eviction_ChoosesTheSameVictimEveryRun()
        {
            // Eviction order must not vary, or two identical sessions diverge in
            // which queries are cheap and, worse, in what a bounded cache retains.
            static string RunOnce()
            {
                var cache = new NavigationCache(capacity: 4);
                var p = new NavigationProfile(
                    new ElevationCm(100), new ElevationCm(20), new ElevationCm(0),
                    400, 1_500, 400, 2_000);

                for (var band = 0; band < 4; band++)
                    cache.GetOrCompute(Key(p, tideBand: band), () => TrivialPath());
                cache.GetOrCompute(Key(p, tideBand: 2), () => TrivialPath());   // touch
                cache.GetOrCompute(Key(p, tideBand: 0), () => TrivialPath());   // touch
                for (var band = 4; band < 8; band++)
                    cache.GetOrCompute(Key(p, tideBand: band), () => TrivialPath());

                var survivors = "";
                for (var band = 0; band < 8; band++)
                    if (cache.TryPeek(Key(p, tideBand: band), out _)) survivors += band + ",";
                return survivors;
            }

            var expected = RunOnce();
            for (var i = 0; i < 20; i++)
                Assert.Equal(expected, RunOnce(), $"eviction diverged on run {i}");
        }

        [Fact]
        public void TryPeek_DoesNotDisturbStatisticsOrRecency()
        {
            var cache = new NavigationCache();
            var p = Launch();
            cache.GetOrCompute(Key(p), () => TrivialPath());
            cache.ResetStatistics();

            cache.TryPeek(Key(p), out _);
            Assert.Equal(0, cache.Hits);
            Assert.Equal(0, cache.Misses);
        }

        [Fact]
        public void Constructor_RejectsNonPositiveCapacity()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new NavigationCache(capacity: 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => new NavigationCache(capacity: -1));
        }

        // ---- helpers ---------------------------------------------------------

        private static (NavigationGrid Grid, InMemoryBaseElevationSource Base, TerrainDeltaStore Deltas)
            BuildGrid(int flatBedCm)
        {
            var baseSource = new InMemoryBaseElevationSource(flatElevationCm: flatBedCm);
            var deltas = new TerrainDeltaStore();
            return (new NavigationGrid(baseSource, deltas, Tile), baseSource, deltas);
        }

        /// <summary>
        /// A real, distinct NavigationPath for tests that care about caching rather
        /// than routing. A same-cell query returns immediately without searching, so
        /// this is cheap; NavigationPath is sealed with an internal constructor, which
        /// is right, so there is no test double to substitute.
        /// </summary>
        private static NavigationPath TrivialPath()
        {
            var (grid, _, _) = BuildGrid(-2_000);
            return PathFinder.FindPath(grid, Launch(), new ElevationCm(0),
                                       new NavCell(9, 9), new NavCell(9, 9));
        }
    }
}
