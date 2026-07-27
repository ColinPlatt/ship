using System;
using Ship.Geography;
using UnityEngine;
using UnityEngine.Rendering;

namespace Ship.Unity.Presentation
{
    /// <summary>
    /// Turns a decoded <see cref="TileAsset"/> into renderable geometry.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Presentation only. Nothing here feeds back into the simulation: heights are
    /// floats in metres for the GPU, while the authoritative elevation stays integer
    /// centimetres in <see cref="TileAsset"/> and <c>TerrainDeltaStore</c>. PLAN.md
    /// section 6 puts it plainly — Unity rendering and physics are presentation-only.
    /// </para>
    /// <para>
    /// <b>Index format.</b> A 256-cell tile is 65,536 vertices, four more than a 16-bit
    /// index buffer can address. Unity defaults to 16-bit and would silently wrap,
    /// producing scrambled triangles rather than an error, so the mesh explicitly
    /// requests <see cref="IndexFormat.UInt32"/>.
    /// </para>
    /// <para>
    /// <b>Normals use the apron.</b> Edge vertices take their central differences from
    /// apron samples, which are bit-identical to the neighbouring tile's core values.
    /// Two tiles placed side by side therefore compute the same normal at their shared
    /// edge and light continuously; deriving normals from core samples alone would put
    /// a visible crease along every tile boundary.
    /// </para>
    /// </remarks>
    public static class TerrainMeshBuilder
    {
        /// <summary>Authoritative centimetres to Unity metres.</summary>
        public const float CentimetresToMetres = 0.01f;

        /// <summary>
        /// Build a mesh for the tile's authoritative core.
        /// </summary>
        /// <param name="tile">Decoded tile; must carry an int16 elevation layer.</param>
        /// <param name="verticalExaggeration">
        /// Multiplier on height only. 1 is true scale. Bathymetric relief over a few
        /// kilometres is subtle, so a value above 1 is a legitimate readability choice —
        /// but it is a lie about the terrain, so it is explicit rather than a default.
        /// </param>
        public static Mesh Build(TileAsset tile, float verticalExaggeration = 1f)
        {
            if (tile == null) throw new ArgumentNullException(nameof(tile));
            if (verticalExaggeration <= 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(verticalExaggeration),
                    "Vertical exaggeration must be positive.");
            }

            var n = tile.CoreCells;
            var spacing = tile.CellSpacingMetres;
            var apron = tile.ApronCells;
            var vertexCount = n * n;

            var vertices = new Vector3[vertexCount];
            var normals = new Vector3[vertexCount];
            var uvs = new Vector2[vertexCount];

            var heightScale = CentimetresToMetres * verticalExaggeration;
            var uvStep = n > 1 ? 1f / (n - 1) : 0f;

            for (var y = 0; y < n; y++)
            {
                for (var x = 0; x < n; x++)
                {
                    var i = (y * n) + x;
                    var height = tile.ElevationCmAt(x, y) * heightScale;

                    vertices[i] = new Vector3(x * spacing, height, y * spacing);
                    uvs[i] = new Vector2(x * uvStep, y * uvStep);

                    // Central differences across the stored grid. Offsetting by the apron
                    // means x-1 and x+1 stay in range even at x == 0 and x == n-1.
                    var sx = x + apron;
                    var sy = y + apron;
                    var west = tile.StoredElevationCmAt(sx - 1, sy) * heightScale;
                    var east = tile.StoredElevationCmAt(sx + 1, sy) * heightScale;
                    var south = tile.StoredElevationCmAt(sx, sy - 1) * heightScale;
                    var north = tile.StoredElevationCmAt(sx, sy + 1) * heightScale;

                    // Gradient of the height field; the cross product of the two tangents
                    // reduces to this, and normalising keeps it unit length.
                    normals[i] = new Vector3(
                        west - east,
                        2f * spacing,
                        south - north).normalized;
                }
            }

            var quads = (n - 1) * (n - 1);
            var indices = new int[quads * 6];
            var t = 0;
            for (var y = 0; y < n - 1; y++)
            {
                for (var x = 0; x < n - 1; x++)
                {
                    var bl = (y * n) + x;
                    var br = bl + 1;
                    var tl = bl + n;
                    var tr = tl + 1;

                    // Clockwise when viewed from +Y, which is front-facing for Unity's
                    // default culling with this vertex layout.
                    indices[t++] = bl;
                    indices[t++] = tl;
                    indices[t++] = tr;

                    indices[t++] = bl;
                    indices[t++] = tr;
                    indices[t++] = br;
                }
            }

            var mesh = new Mesh
            {
                name = $"Terrain_{tile.RegionId}_{tile.TileX}_{tile.TileY}",
                // Must precede SetVertices: 65,536 vertices overflow a 16-bit buffer.
                indexFormat = IndexFormat.UInt32,
            };
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.uv = uvs;
            mesh.triangles = indices;
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// World-space offset of a tile's south-west core corner, relative to a region
        /// origin in the same projected CRS.
        /// </summary>
        /// <remarks>
        /// Tiles carry absolute projected coordinates (EPSG:2154 metres for Lorient, per
        /// ADR-0002), which run to millions. Placing meshes at those coordinates directly
        /// would destroy float precision in the renderer, so positions are expressed
        /// relative to a chosen region origin — the floating-origin approach PLAN.md
        /// section 4 calls for.
        /// </remarks>
        public static Vector3 LocalOrigin(TileAsset tile, double regionOriginX, double regionOriginY)
        {
            if (tile == null) throw new ArgumentNullException(nameof(tile));
            return new Vector3(
                (float)(tile.OriginXMetres - regionOriginX),
                0f,
                (float)(tile.OriginYMetres - regionOriginY));
        }
    }
}
