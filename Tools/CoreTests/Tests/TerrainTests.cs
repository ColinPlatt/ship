using Ship.CoreTests.Framework;
using Ship.Geography;

namespace Ship.CoreTests.Tests
{
    public sealed class TerrainTests
    {
        private static readonly TileAddress Tile = new(1, 7, 0, 3, 4);

        [Fact]
        public void UnmodifiedTerrain_ReturnsBaseElevationExactly()
        {
            var baseSource = new InMemoryBaseElevationSource(flatElevationCm: -450);
            var store = new TerrainDeltaStore();

            var elevation = store.GetElevation(baseSource, Tile, 10, 20);

            Assert.Equal(-450, elevation.Centimetres);
        }

        [Fact]
        public void UnmodifiedTerrain_RespectsBaseOverridesPerCell()
        {
            var baseSource = new InMemoryBaseElevationSource(flatElevationCm: 0);
            baseSource.SetOverride(Tile, 5, 5, 1234);
            var store = new TerrainDeltaStore();

            Assert.Equal(1234, store.GetElevation(baseSource, Tile, 5, 5).Centimetres);
            Assert.Equal(0, store.GetElevation(baseSource, Tile, 5, 6).Centimetres);
        }

        [Fact]
        public void ApplyDelta_SumsAcrossAllThreeLayers()
        {
            var baseSource = new InMemoryBaseElevationSource(flatElevationCm: 100);
            var store = new TerrainDeltaStore();

            store.ApplyDelta(TerrainDeltaLayer.Scenario, Tile, 8, 8, deltaCm: 50);
            store.ApplyDelta(TerrainDeltaLayer.Earthworks, Tile, 8, 8, deltaCm: -200);
            store.ApplyDelta(TerrainDeltaLayer.Sediment, Tile, 8, 8, deltaCm: 5);

            // currentElevation = baseElevation + scenarioDelta + earthworksDelta + sedimentDelta
            var elevation = store.GetElevation(baseSource, Tile, 8, 8);
            Assert.Equal(100 + 50 - 200 + 5, elevation.Centimetres);
        }

        [Fact]
        public void ApplyDelta_IsSparse_OnlyTouchedCellsChange()
        {
            var baseSource = new InMemoryBaseElevationSource(flatElevationCm: 0);
            var store = new TerrainDeltaStore();

            store.ApplyDelta(TerrainDeltaLayer.Earthworks, Tile, 8, 8, deltaCm: -500);

            Assert.Equal(-500, store.GetElevation(baseSource, Tile, 8, 8).Centimetres);
            // Neighbouring cell within the same 16x16 block is untouched.
            Assert.Equal(0, store.GetElevation(baseSource, Tile, 9, 8).Centimetres);
            // A cell in a different tile entirely is untouched.
            var otherTile = new TileAddress(1, 7, 0, 3, 5);
            Assert.Equal(0, store.GetElevation(baseSource, otherTile, 8, 8).Centimetres);
        }

        [Fact]
        public void ApplyDelta_AccumulatesRepeatedEditsToSameCell()
        {
            var baseSource = new InMemoryBaseElevationSource(flatElevationCm: 0);
            var store = new TerrainDeltaStore();

            store.ApplyDelta(TerrainDeltaLayer.Earthworks, Tile, 3, 3, deltaCm: -100);
            store.ApplyDelta(TerrainDeltaLayer.Earthworks, Tile, 3, 3, deltaCm: -50);

            Assert.Equal(-150, store.GetElevation(baseSource, Tile, 3, 3).Centimetres);
        }

        [Fact]
        public void TileRevision_IncrementsMonotonically()
        {
            var store = new TerrainDeltaStore();
            Assert.Equal(0, store.GetTileRevision(Tile));

            int r1 = store.ApplyDelta(TerrainDeltaLayer.Earthworks, Tile, 1, 1, 10);
            int r2 = store.ApplyDelta(TerrainDeltaLayer.Sediment, Tile, 2, 2, 20);

            Assert.Equal(1, r1);
            Assert.Equal(2, r2);
            Assert.Equal(2, store.GetTileRevision(Tile));
        }

        [Fact]
        public void Fingerprint_IsOrderIndependent_ForEditsToDifferentCells()
        {
            var storeA = new TerrainDeltaStore();
            storeA.ApplyDelta(TerrainDeltaLayer.Earthworks, Tile, 1, 1, 10);
            storeA.ApplyDelta(TerrainDeltaLayer.Sediment, Tile, 20, 20, -30);

            var storeB = new TerrainDeltaStore();
            storeB.ApplyDelta(TerrainDeltaLayer.Sediment, Tile, 20, 20, -30);
            storeB.ApplyDelta(TerrainDeltaLayer.Earthworks, Tile, 1, 1, 10);

            Assert.Equal(storeA.ComputeFingerprint(), storeB.ComputeFingerprint());
        }

        [Fact]
        public void Fingerprint_ChangesWhenTerrainChanges()
        {
            var store = new TerrainDeltaStore();
            ulong before = store.ComputeFingerprint();
            store.ApplyDelta(TerrainDeltaLayer.Earthworks, Tile, 1, 1, 10);
            ulong after = store.ComputeFingerprint();
            Assert.NotEqual(before, after);
        }

        [Fact]
        public void CellOutOfBounds_Throws()
        {
            var baseSource = new InMemoryBaseElevationSource();
            var store = new TerrainDeltaStore();
            Assert.Throws<System.ArgumentOutOfRangeException>(() => store.GetElevation(baseSource, Tile, 256, 0));
            Assert.Throws<System.ArgumentOutOfRangeException>(() => store.ApplyDelta(TerrainDeltaLayer.Earthworks, Tile, -1, 0, 1));
        }
    }
}
