using System;
using System.IO;
using Ship.Geography;
using Ship.Unity.Presentation;
using Ship.Unity.Runtime;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Ship.Editor.Gis
{
    /// <summary>
    /// Generates the harbour viewer scene from code.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The scene is generated rather than hand-authored so it can be reviewed as a diff
    /// and rebuilt deterministically. A <c>.unity</c> file is opaque YAML full of
    /// generated GUIDs and file ids; a reviewer cannot tell from that diff whether the
    /// camera is pointed at the terrain, and a merge conflict inside one is close to
    /// unresolvable. This method is the readable source of truth.
    /// </para>
    /// <para>
    /// Runnable headlessly, which is the only way it can be verified here:
    /// <c>Unity -batchmode -quit -executeMethod Ship.Editor.Gis.HarbourSceneBuilder.Build</c>
    /// </para>
    /// </remarks>
    public static class HarbourSceneBuilder
    {
        public const string ScenePath = "Assets/Scenes/Harbour.unity";

        private const string DefaultTilePath = "Tools/GisPipeline/out/tiles/lorient/0/tile_0_0.bin";

        [MenuItem("Ship/Rebuild Harbour Scene")]
        public static void Build()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var terrain = BuildTerrain(out var extentMetres, out var tile);
            BuildLight();
            BuildCamera(extentMetres);
            BuildSimulation();

            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath) ?? "Assets/Scenes");
            if (!EditorSceneManager.SaveScene(scene, ScenePath))
            {
                throw new InvalidOperationException($"Failed to save scene to {ScenePath}.");
            }

            var where = tile != null
                ? $"{tile.RegionId} tile ({tile.TileX},{tile.TileY}), {tile.CoreCells} cells at "
                  + $"{tile.CellSpacingMetres} m = {extentMetres:F0} m across"
                : "no tile found; terrain object is present but empty";
            Debug.Log($"[HarbourSceneBuilder] Wrote {ScenePath}. {where}. "
                      + $"Root objects: {scene.GetRootGameObjects().Length}.");
        }

        private static GameObject BuildTerrain(out float extentMetres, out TileAsset tile)
        {
            var go = new GameObject("Terrain", typeof(MeshFilter), typeof(MeshRenderer));
            var view = go.AddComponent<TerrainTileView>();
            view.TilePath = DefaultTilePath;
            view.Rebuild();

            tile = view.Tile;
            // Fall back to a plausible span so the camera is still sensibly framed when
            // no tile is present, rather than sitting at the origin looking at nothing.
            extentMetres = tile != null ? (tile.CoreCells - 1) * tile.CellSpacingMetres : 2000f;

            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = ResolveTerrainMaterial();
            return go;
        }

        /// <summary>
        /// URP rejects the built-in default material and renders magenta. Ask the active
        /// pipeline for its own default instead of hard-coding a shader name.
        /// </summary>
        private static Material ResolveTerrainMaterial()
        {
            var pipeline = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
            if (pipeline != null && pipeline.defaultMaterial != null)
            {
                return pipeline.defaultMaterial;
            }

            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            return shader != null ? new Material(shader) : null;
        }

        private static void BuildLight()
        {
            var go = new GameObject("Directional Light");
            var light = go.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.1f;
            light.shadows = LightShadows.Soft;
            // Low sun angle: bathymetric relief is shallow relative to its horizontal
            // extent, and grazing light is what makes channels and banks legible.
            go.transform.rotation = Quaternion.Euler(28f, 140f, 0f);
        }

        private static void BuildCamera(float extentMetres)
        {
            var go = new GameObject("Main Camera", typeof(Camera));
            go.tag = "MainCamera";
            var camera = go.GetComponent<Camera>();

            // Frame the whole tile from one corner, looking at its centre.
            var centre = new Vector3(extentMetres * 0.5f, 0f, extentMetres * 0.5f);
            var eye = centre + new Vector3(-extentMetres * 0.6f, extentMetres * 0.5f, -extentMetres * 0.6f);
            go.transform.position = eye;
            go.transform.LookAt(centre);

            camera.nearClipPlane = 1f;
            // Generous far plane: the tile diagonal alone is ~2.9 km at 8 m spacing.
            camera.farClipPlane = Mathf.Max(5000f, extentMetres * 4f);
            camera.clearFlags = CameraClearFlags.Skybox;
        }

        private static void BuildSimulation()
        {
            var go = new GameObject("Simulation");
            go.AddComponent<SimulationHost>();
        }
    }
}
