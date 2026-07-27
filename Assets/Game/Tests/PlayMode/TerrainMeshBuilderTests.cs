using System;
using System.IO;
using NUnit.Framework;
using Ship.Geography;
using Ship.Unity.Presentation;
using UnityEngine;
using UnityEngine.Rendering;

namespace Ship.Tests.PlayMode
{
    /// <summary>
    /// Geometry checks for <see cref="TerrainMeshBuilder"/>, run against a real
    /// pipeline tile where one is available.
    /// </summary>
    /// <remarks>
    /// These assert that the mesh actually matches the elevation data, which is the
    /// part that cannot be eyeballed reliably: a mesh with the wrong winding, a
    /// silently truncated index buffer, or heights off by a factor of 100 still looks
    /// like terrain in a screenshot.
    /// </remarks>
    public sealed class TerrainMeshBuilderTests
    {
        private Mesh _mesh;

        private static string TilePath =>
            Path.GetFullPath(Path.Combine(
                Application.dataPath, "..", "Tools", "GisPipeline",
                "out", "tiles", "lorient", "0", "tile_0_0.bin"));

        private static bool TileAvailable => File.Exists(TilePath);

        private static TileAsset LoadTile() => TileDecoder.Decode(File.ReadAllBytes(TilePath));

        private Mesh Build(TileAsset tile, float exaggeration = 1f)
        {
            _mesh = TerrainMeshBuilder.Build(tile, exaggeration);
            return _mesh;
        }

        [TearDown]
        public void TearDown()
        {
            if (_mesh != null) UnityEngine.Object.DestroyImmediate(_mesh);
            _mesh = null;
        }

        [Test]
        public void Build_UsesA32BitIndexBuffer()
        {
            // 256x256 is 65,536 vertices, four over the 16-bit limit. Unity defaults to
            // 16-bit and wraps silently rather than throwing, so this is the one property
            // whose failure would be invisible in a screenshot.
            if (!TileAvailable) { Assert.Ignore("no pipeline tiles; run Tools/GisPipeline"); return; }

            var tile = LoadTile();
            var mesh = Build(tile);

            Assert.AreEqual(IndexFormat.UInt32, mesh.indexFormat);
            Assert.Greater(tile.CoreCells * tile.CoreCells, 65535,
                "if this ever fails the 32-bit requirement above no longer holds");
        }

        [Test]
        public void Build_ProducesOneVertexPerCoreCell()
        {
            if (!TileAvailable) { Assert.Ignore("no pipeline tiles; run Tools/GisPipeline"); return; }

            var tile = LoadTile();
            var mesh = Build(tile);
            var n = tile.CoreCells;

            Assert.AreEqual(n * n, mesh.vertexCount);
            Assert.AreEqual((n - 1) * (n - 1) * 6, mesh.triangles.Length);
            Assert.AreEqual(mesh.vertexCount, mesh.normals.Length);
            Assert.AreEqual(mesh.vertexCount, mesh.uv.Length);
        }

        [Test]
        public void Build_PlacesVerticesAtTheirElevation()
        {
            // The load-bearing correctness property: vertex height must be the decoded
            // centimetre value converted to metres, not a rescaled or offset version.
            if (!TileAvailable) { Assert.Ignore("no pipeline tiles; run Tools/GisPipeline"); return; }

            var tile = LoadTile();
            var mesh = Build(tile);
            var verts = mesh.vertices;
            var n = tile.CoreCells;

            foreach (var (x, y) in new[] { (0, 0), (1, 0), (0, 1), (n / 2, n / 3), (n - 1, n - 1) })
            {
                var v = verts[(y * n) + x];
                var expectedHeight = tile.ElevationCmAt(x, y) * TerrainMeshBuilder.CentimetresToMetres;

                Assert.AreEqual(expectedHeight, v.y, 1e-4f, $"height at ({x},{y})");
                Assert.AreEqual(x * tile.CellSpacingMetres, v.x, 1e-3f, $"x at ({x},{y})");
                Assert.AreEqual(y * tile.CellSpacingMetres, v.z, 1e-3f, $"z at ({x},{y})");
            }
        }

        [Test]
        public void Build_AppliesVerticalExaggerationToHeightOnly()
        {
            if (!TileAvailable) { Assert.Ignore("no pipeline tiles; run Tools/GisPipeline"); return; }

            var tile = LoadTile();
            var plain = TerrainMeshBuilder.Build(tile, 1f);
            var plainVerts = plain.vertices;
            UnityEngine.Object.DestroyImmediate(plain);

            var exaggerated = Build(tile, 3f);
            var exVerts = exaggerated.vertices;

            var i = (10 * tile.CoreCells) + 10;
            Assert.AreEqual(plainVerts[i].y * 3f, exVerts[i].y, 1e-3f, "height must scale");
            Assert.AreEqual(plainVerts[i].x, exVerts[i].x, 1e-4f, "x must not scale");
            Assert.AreEqual(plainVerts[i].z, exVerts[i].z, 1e-4f, "z must not scale");
        }

        [Test]
        public void Build_ProducesFiniteUpwardNormals()
        {
            if (!TileAvailable) { Assert.Ignore("no pipeline tiles; run Tools/GisPipeline"); return; }

            var tile = LoadTile();
            var mesh = Build(tile);

            foreach (var nrm in mesh.normals)
            {
                Assert.IsFalse(float.IsNaN(nrm.x) || float.IsNaN(nrm.y) || float.IsNaN(nrm.z),
                    "normal contains NaN");
                Assert.AreEqual(1f, nrm.magnitude, 1e-3f, "normal must be unit length");
                Assert.Greater(nrm.y, 0f, "a heightfield normal always points broadly upward");
            }
        }

        [Test]
        public void Build_ComputesEdgeNormalsFromTheApron()
        {
            // An edge vertex must use the apron sample outside the core. If it clamped to
            // itself instead, its normal would differ from the interior formula and tiles
            // would light with a crease along every shared boundary.
            if (!TileAvailable) { Assert.Ignore("no pipeline tiles; run Tools/GisPipeline"); return; }

            var tile = LoadTile();
            var mesh = Build(tile);
            var normals = mesh.normals;
            var n = tile.CoreCells;
            var apron = tile.ApronCells;
            var scale = TerrainMeshBuilder.CentimetresToMetres;

            // Recompute the west-edge normal independently, straight from the apron.
            const int y = 40;
            var sx = 0 + apron;
            var sy = y + apron;
            var expected = new Vector3(
                (tile.StoredElevationCmAt(sx - 1, sy) - tile.StoredElevationCmAt(sx + 1, sy)) * scale,
                2f * tile.CellSpacingMetres,
                (tile.StoredElevationCmAt(sx, sy - 1) - tile.StoredElevationCmAt(sx, sy + 1)) * scale).normalized;

            var actual = normals[(y * n) + 0];
            Assert.AreEqual(expected.x, actual.x, 1e-4f);
            Assert.AreEqual(expected.y, actual.y, 1e-4f);
            Assert.AreEqual(expected.z, actual.z, 1e-4f);
        }

        [Test]
        public void Build_BoundsSpanTheTileFootprint()
        {
            if (!TileAvailable) { Assert.Ignore("no pipeline tiles; run Tools/GisPipeline"); return; }

            var tile = LoadTile();
            var mesh = Build(tile);
            var expectedSpan = (tile.CoreCells - 1) * tile.CellSpacingMetres;

            Assert.AreEqual(expectedSpan, mesh.bounds.size.x, 1f, "x footprint");
            Assert.AreEqual(expectedSpan, mesh.bounds.size.z, 1f, "z footprint");
            Assert.Greater(mesh.bounds.size.y, 0f, "terrain must have vertical relief");
        }

        [Test]
        public void Build_WindsTrianglesFrontFacingFromAbove()
        {
            // Wrong winding renders an invisible surface when viewed from a camera above,
            // which reads as "the mesh did not load" rather than as a winding bug.
            if (!TileAvailable) { Assert.Ignore("no pipeline tiles; run Tools/GisPipeline"); return; }

            var tile = LoadTile();
            var mesh = Build(tile);
            var v = mesh.vertices;
            var tris = mesh.triangles;

            var upward = 0;
            var sampled = 0;
            for (var i = 0; i + 2 < tris.Length && sampled < 200; i += 3 * 97, sampled++)
            {
                var a = v[tris[i]];
                var b = v[tris[i + 1]];
                var c = v[tris[i + 2]];
                if (Vector3.Cross(b - a, c - a).y > 0f) upward++;
            }

            Assert.Greater(sampled, 0);
            Assert.AreEqual(sampled, upward,
                "every sampled triangle should face upward under Unity's winding");
        }

        [Test]
        public void LocalOrigin_IsRelativeToTheRegionOrigin()
        {
            // Absolute EPSG:2154 coordinates run to millions of metres; using them as
            // world positions would wreck float precision in the renderer.
            if (!TileAvailable) { Assert.Ignore("no pipeline tiles; run Tools/GisPipeline"); return; }

            var tile = LoadTile();
            var origin = TerrainMeshBuilder.LocalOrigin(tile, tile.OriginXMetres, tile.OriginYMetres);

            Assert.AreEqual(0f, origin.x, 1e-3f, "a tile at the region origin sits at zero");
            Assert.AreEqual(0f, origin.z, 1e-3f);
            Assert.Greater(tile.OriginXMetres, 100000d,
                "sanity: projected coordinates really are large enough to matter");
        }

        [Test]
        public void Build_RejectsNullAndNonPositiveExaggeration()
        {
            Assert.Throws<ArgumentNullException>(() => TerrainMeshBuilder.Build(null));
            if (!TileAvailable) return;
            var tile = LoadTile();
            Assert.Throws<ArgumentOutOfRangeException>(() => TerrainMeshBuilder.Build(tile, 0f));
            Assert.Throws<ArgumentOutOfRangeException>(() => TerrainMeshBuilder.Build(tile, -1f));
        }
    }
}
