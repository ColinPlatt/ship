using System;
using System.IO;
using Ship.Geography;
using UnityEngine;

namespace Ship.Unity.Presentation
{
    /// <summary>
    /// Loads one pipeline tile and shows it. The first component in the project that
    /// puts authoritative geographic data on screen.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <c>[ExecuteAlways]</c> so the terrain appears in the editor without entering play
    /// mode. Without it the scene would look empty until you pressed play, which reads
    /// as a broken scene rather than a deferred load.
    /// </para>
    /// <para>
    /// <b>This is a development loader, not the shipping path.</b> It reads a loose file
    /// by project-relative path, which works in the editor and fails in a player build
    /// because <c>Tools/</c> is not packaged. PLAN.md section 4 specifies Addressables
    /// for tile streaming; that is M1 work. The path is left obvious rather than hidden
    /// so this is not mistaken for the real thing.
    /// </para>
    /// <para>
    /// A missing tile logs a warning and leaves the object empty rather than throwing.
    /// Tools/GisPipeline/out is gitignored, so a fresh clone legitimately has no tiles,
    /// and an exception on every domain reload would be noise rather than signal.
    /// </para>
    /// </remarks>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    [AddComponentMenu("Ship/Terrain Tile View")]
    public sealed class TerrainTileView : MonoBehaviour
    {
        [SerializeField]
        [Tooltip("Tile path relative to the project root (the folder containing Assets/).")]
        private string _tilePath = "Tools/GisPipeline/out/tiles/lorient/0/tile_0_0.bin";

        [SerializeField]
        [Tooltip("Height multiplier. 1 is true scale; bathymetric relief over a few km is " +
                 "subtle, so a larger value aids readability at the cost of being a lie.")]
        private float _verticalExaggeration = 1f;

        [SerializeField]
        [Tooltip("Rebuild whenever values change in the inspector.")]
        private bool _rebuildOnValidate = true;

        private Mesh _mesh;

        /// <summary>The decoded tile, or null when nothing has loaded.</summary>
        public TileAsset Tile { get; private set; }

        /// <summary>True when a mesh is currently displayed.</summary>
        public bool HasMesh => _mesh != null;

        public string TilePath
        {
            get => _tilePath;
            set => _tilePath = value;
        }

        private void OnEnable() => Rebuild();

        private void OnValidate()
        {
            if (_verticalExaggeration <= 0f) _verticalExaggeration = 1f;
            if (!_rebuildOnValidate || !isActiveAndEnabled) return;

            // Rebuilding here directly would call DestroyImmediate inside a serialization
            // callback, which Unity refuses with a warning. Defer to the next editor tick,
            // and re-check the component still exists: the inspector edit that triggered
            // this may have been a delete.
#if UNITY_EDITOR
            UnityEditor.EditorApplication.delayCall += () =>
            {
                if (this != null && isActiveAndEnabled) Rebuild();
            };
#else
            Rebuild();
#endif
        }

        private void OnDisable() => ReleaseMesh();

        /// <summary>Resolve the configured path, decode the tile, and rebuild the mesh.</summary>
        public void Rebuild()
        {
            var fullPath = ResolvePath(_tilePath);
            if (!File.Exists(fullPath))
            {
                Debug.LogWarning(
                    $"[TerrainTileView] No tile at '{fullPath}'. Run Tools/GisPipeline to generate "
                    + "it (Tools/GisPipeline/out is gitignored, so a fresh clone has none).", this);
                ReleaseMesh();
                return;
            }

            TileAsset tile;
            try
            {
                tile = TileDecoder.Decode(File.ReadAllBytes(fullPath));
            }
            catch (TileFormatException ex)
            {
                Debug.LogError($"[TerrainTileView] '{fullPath}' is not a usable tile: {ex.Message}", this);
                ReleaseMesh();
                return;
            }

            Tile = tile;
            ReleaseMesh();
            _mesh = TerrainMeshBuilder.Build(tile, _verticalExaggeration);

            // Without DontSave, saving a scene containing this component embeds all
            // 65,536 vertices into the .unity file — a 7 MB scene whose diff is
            // unreviewable, for geometry that is fully derived from the tile and is
            // rebuilt on load anyway.
            _mesh.hideFlags = HideFlags.DontSave;

            GetComponent<MeshFilter>().sharedMesh = _mesh;
        }

        /// <summary>Project-root-relative paths resolve against the folder containing Assets/.</summary>
        public static string ResolvePath(string relativeOrAbsolute)
        {
            if (string.IsNullOrWhiteSpace(relativeOrAbsolute)) return string.Empty;
            if (Path.IsPathRooted(relativeOrAbsolute)) return relativeOrAbsolute;
            var projectRoot = Directory.GetParent(Application.dataPath)?.FullName ?? Application.dataPath;
            return Path.GetFullPath(Path.Combine(projectRoot, relativeOrAbsolute));
        }

        private void ReleaseMesh()
        {
            if (_mesh == null) return;

            // Meshes built at runtime are not owned by the asset database, so nothing
            // else will collect them. Leaking one per domain reload adds up quickly at
            // 65,536 vertices each.
            var filter = GetComponent<MeshFilter>();
            if (filter != null && ReferenceEquals(filter.sharedMesh, _mesh)) filter.sharedMesh = null;

            if (Application.isPlaying) Destroy(_mesh);
            else DestroyImmediate(_mesh);
            _mesh = null;
        }
    }
}
