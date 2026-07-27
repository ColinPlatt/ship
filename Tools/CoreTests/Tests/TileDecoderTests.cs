using System;
using System.IO;
using Ship.CoreTests.Framework;
using Ship.Geography;

namespace Ship.CoreTests.Tests
{
    /// <summary>
    /// Decodes the real tiles produced by Tools/GisPipeline.
    /// </summary>
    /// <remarks>
    /// These run against actual EMODnet-derived output rather than synthetic bytes,
    /// because the property that matters is that the C# reader and the Python writer
    /// agree on a packed binary layout. A fixture written by the same C# code would
    /// pass whether or not it matched the pipeline.
    ///
    /// If the tiles are absent (a clean checkout, since Tools/GisPipeline/out is
    /// gitignored) the tests skip rather than fail — a missing regenerable artifact is
    /// not a defect in the decoder.
    /// </remarks>
    public sealed class TileDecoderTests
    {
        // AppContext.BaseDirectory is Tools/CoreTests/obj, so two levels up is Tools/.
        private static readonly string TileDir = Path.Combine(
            AppContext.BaseDirectory, "..", "..", "GisPipeline", "out", "tiles", "lorient", "0");

        private static string TilePath(int x, int y) =>
            Path.GetFullPath(Path.Combine(TileDir, $"tile_{x}_{y}.bin"));

        private static bool _skipAnnounced;

        /// <summary>
        /// True when the pipeline output is present. Tools/GisPipeline/out is gitignored,
        /// so a clean checkout legitimately has no tiles and these tests cannot run.
        /// </summary>
        /// <remarks>
        /// The skip is announced on stdout rather than passing quietly. An earlier version
        /// of this file had one path segment too many and every test here returned early —
        /// twelve green tests that asserted nothing. A skip that looks identical to a pass
        /// is worse than no test, so it now says so out loud.
        /// </remarks>
        private static bool TilesAvailable
        {
            get
            {
                if (File.Exists(TilePath(0, 0))) return true;
                if (!_skipAnnounced)
                {
                    _skipAnnounced = true;
                    Console.WriteLine(
                        $"  NOTE  TileDecoderTests skipped: no tiles at {Path.GetFullPath(TileDir)}. "
                        + "Run Tools/GisPipeline to generate them.");
                }
                return false;
            }
        }

        private static TileAsset Load(int x, int y) => TileDecoder.Decode(File.ReadAllBytes(TilePath(x, y)));

        [Fact]
        public void Decode_ReadsTheHeaderThePipelineWrote()
        {
            if (!TilesAvailable) return;

            var tile = Load(0, 0);
            Assert.Equal("lorient", tile.RegionId);
            Assert.Equal("emodnet-dtm2022-r1", tile.DatasetVersion);
            Assert.Equal(2154, tile.CrsEpsg, "Lambert-93, per ADR-0002");
            Assert.Equal(256, tile.CoreCells);
            Assert.Equal(1, tile.ApronCells);
            Assert.Equal(258, tile.StoredSize);
            Assert.Equal(8f, tile.CellSpacingMetres, "8 m core spacing, per PLAN.md section 4");
            Assert.Equal("LAT", tile.VerticalDatumWater);
        }

        [Fact]
        public void Decode_PreservesTheUnresolvedLandDatum()
        {
            // ADR-0002 records that the land vertical datum is undocumented upstream and
            // must not be assumed. The decoder must surface that verbatim rather than
            // normalising it into something that looks authoritative.
            if (!TilesAvailable) return;

            var tile = Load(0, 0);
            Assert.Equal("UNSPECIFIED_SOURCE_MOSAIC", tile.VerticalDatumLand);
        }

        [Fact]
        public void Decode_ReadsBothLayersAtTheStoredSize()
        {
            if (!TilesAvailable) return;

            var tile = Load(0, 0);
            Assert.Equal(2, tile.Layers.Length);

            var elevation = tile.FindLayer(TileLayerType.ElevationCm);
            Assert.True(elevation != null, "elevation layer must be present");
            Assert.Equal(TileDtype.Int16, elevation!.DtypeCode);
            Assert.Equal(258, elevation.Rows);
            Assert.Equal(258 * 258, elevation.Int16Values!.Length);

            var water = tile.FindLayer(TileLayerType.WaterMask);
            Assert.True(water != null, "water mask layer must be present");
            Assert.Equal(TileDtype.UInt8, water!.DtypeCode);
            Assert.Equal(258 * 258, water.UInt8Values!.Length);
        }

        [Fact]
        public void Decode_ProducesPlausibleSeabedElevations()
        {
            // Lorient is a harbour: the tile must contain real signed bathymetry, not
            // zeros or a constant. Land positive, seabed negative, in one representation.
            if (!TilesAvailable) return;

            var tile = Load(0, 0);
            int min = int.MaxValue, max = int.MinValue, negatives = 0;
            for (var y = 0; y < tile.CoreCells; y++)
            {
                for (var x = 0; x < tile.CoreCells; x++)
                {
                    int v = tile.ElevationCmAt(x, y);
                    if (v < min) min = v;
                    if (v > max) max = v;
                    if (v < 0) negatives++;
                }
            }

            Assert.True(negatives > 0, "a harbour tile must contain some seabed below datum");
            Assert.True(min != max, "elevations must vary, not be a constant fill");
            Assert.True(min > -1_000_00, $"min {min} cm is deeper than 1 km; suspect byte order");
            Assert.True(max < 1_000_00, $"max {max} cm is higher than 1 km; suspect byte order");
        }

        [Fact]
        public void ElevationCmAt_IsApronRelative_SoCoreZeroIsTheFirstAuthoritativeCell()
        {
            if (!TilesAvailable) return;

            var tile = Load(0, 0);
            var layer = tile.FindLayer(TileLayerType.ElevationCm);

            // Core (0,0) must be the stored cell at (apron, apron), not stored (0,0).
            var expected = layer!.Int16Values![(tile.ApronCells * layer.Cols) + tile.ApronCells];
            Assert.Equal(expected, tile.ElevationCmAt(0, 0));
        }

        [Fact]
        public void ElevationCmAt_RejectsCoordinatesOutsideTheCore()
        {
            if (!TilesAvailable) return;

            var tile = Load(0, 0);
            Assert.Throws<ArgumentOutOfRangeException>(() => tile.ElevationCmAt(-1, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => tile.ElevationCmAt(0, tile.CoreCells));
        }

        [Fact]
        public void Decode_RejectsACorruptedByte()
        {
            // The content hash exists so a truncated download or partial write surfaces
            // here, not as an inexplicable navigation bug later.
            if (!TilesAvailable) return;

            var bytes = File.ReadAllBytes(TilePath(0, 0));
            bytes[bytes.Length - 1] ^= 0xFF;
            var ex = Assert.Throws<TileFormatException>(() => TileDecoder.Decode(bytes));
            Assert.True(ex.Message.Contains("content hash"), $"unexpected message: {ex.Message}");
        }

        [Fact]
        public void Decode_RejectsBadMagic()
        {
            if (!TilesAvailable) return;

            var bytes = File.ReadAllBytes(TilePath(0, 0));
            bytes[0] = (byte)'X';
            Assert.Throws<TileFormatException>(() => TileDecoder.Decode(bytes));
        }

        [Fact]
        public void Decode_RejectsATruncatedFile()
        {
            if (!TilesAvailable) return;

            var bytes = File.ReadAllBytes(TilePath(0, 0));
            var truncated = new byte[100];
            Buffer.BlockCopy(bytes, 0, truncated, 0, truncated.Length);
            Assert.Throws<TileFormatException>(() => TileDecoder.Decode(truncated));
        }

        [Fact]
        public void SharedEdges_AreExactlyEqualBetweenNeighbours()
        {
            // PLAN.md section 4: "Shared-edge ownership and quantization must produce
            // identical edge samples." The Python suite asserts this on its own output;
            // this asserts the C# reader sees the same, which is what actually matters
            // for a seam between two tiles rendered side by side.
            if (!TilesAvailable || !File.Exists(TilePath(1, 0))) return;

            var west = Load(0, 0);
            var east = Load(1, 0);

            for (var y = 0; y < west.CoreCells; y++)
            {
                Assert.Equal(
                    west.ElevationCmAt(west.CoreCells - 1, y),
                    WestApronColumnOf(east, y),
                    $"shared edge mismatch at row {y}");
            }
        }

        /// <summary>
        /// The east tile's western apron column, which covers the same ground as the west
        /// tile's last core column. That overlap is the whole point of the apron: seam-safe
        /// derived data requires both sides to sample an identical value there.
        /// </summary>
        private static short WestApronColumnOf(TileAsset east, int coreY)
        {
            var layer = east.FindLayer(TileLayerType.ElevationCm)!;
            var row = coreY + east.ApronCells;
            return layer.Int16Values![row * layer.Cols];   // stored column 0 = apron
        }

        // ---- TileBaseElevationSource ----------------------------------------

        [Fact]
        public void ElevationSource_ServesLoadedTilesAndFlagsMissingOnesAsDeep()
        {
            if (!TilesAvailable) return;

            var tile = Load(0, 0);
            var address = TileBaseElevationSource.AddressOf(tile, datasetVersionId: 1, regionId: 7);
            var source = new TileBaseElevationSource();
            source.Add(address, tile);

            Assert.Equal(1, source.LoadedTileCount);
            Assert.Equal(tile.ElevationCmAt(5, 5), source.GetBaseElevationCm(address, 5, 5));

            var absent = new TileAddress(1, 7, 0, 99, 99);
            Assert.True(source.GetBaseElevationCm(absent, 0, 0) < -10_000,
                "an unloaded tile must read as deep water, never as land");
        }

        [Fact]
        public void ElevationSource_KeysOnTheFullAddress_SoDatasetVersionsDoNotMix()
        {
            if (!TilesAvailable) return;

            var tile = Load(0, 0);
            var v1 = TileBaseElevationSource.AddressOf(tile, datasetVersionId: 1, regionId: 7);
            var v2 = TileBaseElevationSource.AddressOf(tile, datasetVersionId: 2, regionId: 7);

            var source = new TileBaseElevationSource();
            source.Add(v1, tile);

            Assert.True(source.Contains(v1));
            Assert.False(source.Contains(v2), "a different dataset version must be a distinct entry");
        }
    }
}
