using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace Ship.Geography
{
    /// <summary>Layer type codes written by the offline pipeline.</summary>
    public static class TileLayerType
    {
        public const int ElevationCm = 1;
        public const int WaterMask = 2;
    }

    /// <summary>Element type codes written by the offline pipeline.</summary>
    public static class TileDtype
    {
        public const int Int16 = 1;
        public const int UInt8 = 2;
    }

    /// <summary>One decoded layer: a row-major grid covering core + apron.</summary>
    public sealed class TileLayer
    {
        public int LayerId { get; internal set; }
        public int LayerType { get; internal set; }
        public int DtypeCode { get; internal set; }
        public int Rows { get; internal set; }
        public int Cols { get; internal set; }
        public int UncertaintyClass { get; internal set; }
        public string SourceDatasetId { get; internal set; } = string.Empty;

        /// <summary>
        /// Populated when <see cref="DtypeCode"/> is <see cref="TileDtype.Int16"/>, null
        /// otherwise. Exactly one of the two payload arrays is non-null; the dtype code
        /// says which, so a caller that checks it never has to null-test.
        /// </summary>
        public short[]? Int16Values { get; internal set; }

        /// <summary>
        /// Populated when <see cref="DtypeCode"/> is <see cref="TileDtype.UInt8"/>, null
        /// otherwise. See <see cref="Int16Values"/>.
        /// </summary>
        public byte[]? UInt8Values { get; internal set; }
    }

    /// <summary>
    /// A decoded `.bin` tile produced by Tools/GisPipeline. Mirrors the layout in
    /// <c>gis_pipeline/tile_format.py</c> and PLAN.md section 4.
    /// </summary>
    public sealed class TileAsset
    {
        public string DatasetVersion { get; internal set; } = string.Empty;
        public string RegionId { get; internal set; } = string.Empty;
        public int Lod { get; internal set; }
        public int TileX { get; internal set; }
        public int TileY { get; internal set; }
        public double AnchorLat { get; internal set; }
        public double AnchorLon { get; internal set; }
        public int CrsEpsg { get; internal set; }
        public string HorizontalDatum { get; internal set; } = string.Empty;
        public double OriginXMetres { get; internal set; }
        public double OriginYMetres { get; internal set; }
        public float CellSpacingMetres { get; internal set; }
        public int CoreCells { get; internal set; }
        public int ApronCells { get; internal set; }
        public string VerticalDatumWater { get; internal set; } = string.Empty;
        public string VerticalDatumLand { get; internal set; } = string.Empty;
        public string TideDatum { get; internal set; } = string.Empty;
        public string[] AttributionIds { get; internal set; } = Array.Empty<string>();
        public TileLayer[] Layers { get; internal set; } = Array.Empty<TileLayer>();

        /// <summary>Width/height of the stored grid, i.e. core plus an apron on each edge.</summary>
        public int StoredSize => CoreCells + (2 * ApronCells);

        /// <summary>The first layer of the given type, or null if the tile has none.</summary>
        public TileLayer? FindLayer(int layerType)
        {
            foreach (var layer in Layers)
            {
                if (layer.LayerType == layerType) return layer;
            }
            return null;
        }

        /// <summary>
        /// Signed elevation in centimetres at a <em>core</em> cell. Land is positive and
        /// seabed negative in a single representation (PLAN.md section 5), so callers
        /// never need to know which they are looking at.
        /// </summary>
        /// <remarks>
        /// Core coordinates are apron-relative: (0,0) is the first authoritative cell, not
        /// the first stored cell. The apron ring exists so derived data is seam-safe and is
        /// deliberately not addressable through this method.
        /// </remarks>
        public short ElevationCmAt(int coreX, int coreY)
        {
            if (coreX < 0 || coreX >= CoreCells) throw new ArgumentOutOfRangeException(nameof(coreX));
            if (coreY < 0 || coreY >= CoreCells) throw new ArgumentOutOfRangeException(nameof(coreY));

            var layer = FindLayer(TileLayerType.ElevationCm)
                        ?? throw new TileFormatException("Tile has no elevation layer.");
            var values = layer.Int16Values
                         ?? throw new TileFormatException(
                             $"Elevation layer has dtype code {layer.DtypeCode}; expected int16.");

            var row = coreY + ApronCells;
            var col = coreX + ApronCells;
            return values[(row * layer.Cols) + col];
        }

        /// <summary>
        /// Signed elevation at a <em>stored</em> cell, where (0,0) is the first apron cell
        /// rather than the first authoritative one.
        /// </summary>
        /// <remarks>
        /// Exists so derived data can read across the apron. Computing a surface normal at
        /// a core edge vertex needs the neighbour one cell outside the core; that sample is
        /// exactly what the apron holds, and it is bit-identical to the adjacent tile's
        /// value (PLAN.md section 4), so two tiles rendered side by side agree on the
        /// normal at their shared edge instead of showing a lighting seam.
        ///
        /// Prefer <see cref="ElevationCmAt"/> for anything authoritative. Apron cells are
        /// duplicates of a neighbour's data, not this tile's to own.
        /// </remarks>
        public short StoredElevationCmAt(int storedX, int storedY)
        {
            if (storedX < 0 || storedX >= StoredSize) throw new ArgumentOutOfRangeException(nameof(storedX));
            if (storedY < 0 || storedY >= StoredSize) throw new ArgumentOutOfRangeException(nameof(storedY));

            var layer = FindLayer(TileLayerType.ElevationCm)
                        ?? throw new TileFormatException("Tile has no elevation layer.");
            var values = layer.Int16Values
                         ?? throw new TileFormatException(
                             $"Elevation layer has dtype code {layer.DtypeCode}; expected int16.");

            return values[(storedY * layer.Cols) + storedX];
        }
    }

    public sealed class TileFormatException : Exception
    {
        public TileFormatException(string message) : base(message) { }
    }

    /// <summary>
    /// Reads the binary tile format written by Tools/GisPipeline.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The Python writer packs every field with a '&lt;' struct prefix, meaning
    /// little-endian with no alignment padding. <see cref="BinaryReader"/> is
    /// little-endian on every platform, so field order alone reproduces the layout —
    /// but the absence of padding is the part worth stating: the header is 205 bytes
    /// because nothing is aligned, and inserting a field without updating both sides
    /// silently shifts everything after it.
    /// </para>
    /// <para>
    /// The content hash is verified on decode rather than trusted. A tile is an
    /// on-disk asset that can be truncated by a failed download or partial write, and
    /// a corrupt elevation grid would surface as a navigation bug far from its cause.
    /// </para>
    /// <para>
    /// netstandard2.1 only, per ADR-0003.
    /// </para>
    /// </remarks>
    public static class TileDecoder
    {
        private static readonly byte[] Magic = { (byte)'S', (byte)'G', (byte)'T', (byte)'L' };

        public const int SchemaVersion = 1;
        public const int FixedHeaderSize = 205;
        public const int LayerDirEntrySize = 49;
        public const int ContentHashSize = 32;

        public static TileAsset Decode(byte[] bytes, bool verifyContentHash = true)
        {
            if (bytes == null) throw new ArgumentNullException(nameof(bytes));
            if (bytes.Length < FixedHeaderSize)
            {
                throw new TileFormatException(
                    $"Tile is {bytes.Length} bytes, shorter than the {FixedHeaderSize}-byte header.");
            }

            var tile = new TileAsset();
            using (var stream = new MemoryStream(bytes, writable: false))
            using (var reader = new BinaryReader(stream, Encoding.UTF8))
            {
                var magic = reader.ReadBytes(4);
                for (var i = 0; i < 4; i++)
                {
                    if (magic[i] != Magic[i])
                    {
                        throw new TileFormatException(
                            $"Bad magic {Describe(magic)}; expected 'SGTL'. This is not a tile asset.");
                    }
                }

                int schema = reader.ReadUInt16();
                if (schema != SchemaVersion)
                {
                    throw new TileFormatException(
                        $"Tile schema version {schema} is not supported (this build reads version {SchemaVersion}).");
                }

                tile.DatasetVersion = ReadFixedString(reader, 32);
                tile.RegionId = ReadFixedString(reader, 16);
                tile.Lod = reader.ReadByte();
                tile.TileX = reader.ReadInt32();
                tile.TileY = reader.ReadInt32();
                tile.AnchorLat = reader.ReadDouble();
                tile.AnchorLon = reader.ReadDouble();
                tile.CrsEpsg = (int)reader.ReadUInt32();
                tile.HorizontalDatum = ReadFixedString(reader, 16);
                tile.OriginXMetres = reader.ReadDouble();
                tile.OriginYMetres = reader.ReadDouble();
                tile.CellSpacingMetres = reader.ReadSingle();
                tile.CoreCells = reader.ReadUInt16();
                tile.ApronCells = reader.ReadByte();
                tile.VerticalDatumWater = ReadFixedString(reader, 16);
                tile.VerticalDatumLand = ReadFixedString(reader, 32);
                tile.TideDatum = ReadFixedString(reader, 32);
                int layerCount = reader.ReadUInt16();
                int attributionCount = reader.ReadByte();

                var attributions = new string[attributionCount];
                for (var i = 0; i < attributionCount; i++)
                {
                    attributions[i] = ReadFixedString(reader, 32);
                }
                tile.AttributionIds = attributions;

                var layers = new TileLayer[layerCount];
                var offsets = new uint[layerCount];
                var lengths = new uint[layerCount];
                for (var i = 0; i < layerCount; i++)
                {
                    var layer = new TileLayer
                    {
                        LayerId = reader.ReadUInt16(),
                        LayerType = reader.ReadByte(),
                        DtypeCode = reader.ReadByte(),
                        Rows = reader.ReadUInt16(),
                        Cols = reader.ReadUInt16(),
                    };
                    offsets[i] = reader.ReadUInt32();
                    lengths[i] = reader.ReadUInt32();
                    layer.UncertaintyClass = reader.ReadByte();
                    layer.SourceDatasetId = ReadFixedString(reader, 32);
                    layers[i] = layer;
                }

                var storedHash = reader.ReadBytes(ContentHashSize);
                var payloadStart = (int)stream.Position;

                if (verifyContentHash)
                {
                    VerifyContentHash(bytes, payloadStart, storedHash);
                }

                for (var i = 0; i < layerCount; i++)
                {
                    ReadPayload(bytes, layers[i], offsets[i], lengths[i]);
                }
                tile.Layers = layers;
            }

            ValidateShape(tile);
            return tile;
        }

        /// <summary>
        /// Recompute SHA-256 over the whole file with the hash field itself zeroed, which
        /// is how the writer produced it.
        /// </summary>
        private static void VerifyContentHash(byte[] bytes, int payloadStart, byte[] storedHash)
        {
            var copy = new byte[bytes.Length];
            Buffer.BlockCopy(bytes, 0, copy, 0, bytes.Length);
            var hashFieldStart = payloadStart - ContentHashSize;
            Array.Clear(copy, hashFieldStart, ContentHashSize);

            byte[] computed;
            using (var sha = SHA256.Create())
            {
                computed = sha.ComputeHash(copy);
            }

            for (var i = 0; i < ContentHashSize; i++)
            {
                if (computed[i] != storedHash[i])
                {
                    throw new TileFormatException(
                        "Tile failed its SHA-256 content hash. The file is corrupt or truncated; "
                        + "re-run the GIS pipeline rather than trusting the decoded values.");
                }
            }
        }

        /// <param name="offset">
        /// Absolute offset from the start of the file, not relative to the payload
        /// section. The writer initialises its running offset to the payload start
        /// (`offset = payload_start` in tile_format.py), so adding the payload start
        /// again here would push every layer past the end of the file.
        /// </param>
        private static void ReadPayload(byte[] bytes, TileLayer layer, uint offset, uint length)
        {
            var start = (int)offset;
            var cells = layer.Rows * layer.Cols;

            if (start < 0 || start + (long)length > bytes.Length)
            {
                throw new TileFormatException(
                    $"Layer {layer.LayerId} payload runs past the end of the file "
                    + $"(offset {offset}, length {length}, file {bytes.Length} bytes).");
            }

            switch (layer.DtypeCode)
            {
                case TileDtype.Int16:
                    if (length != cells * 2L)
                    {
                        throw new TileFormatException(
                            $"Layer {layer.LayerId} declares {layer.Rows}x{layer.Cols} int16 "
                            + $"({cells * 2} bytes) but its payload is {length} bytes.");
                    }
                    var shorts = new short[cells];
                    Buffer.BlockCopy(bytes, start, shorts, 0, (int)length);
                    layer.Int16Values = shorts;
                    break;

                case TileDtype.UInt8:
                    if (length != cells)
                    {
                        throw new TileFormatException(
                            $"Layer {layer.LayerId} declares {layer.Rows}x{layer.Cols} uint8 "
                            + $"({cells} bytes) but its payload is {length} bytes.");
                    }
                    var raw = new byte[cells];
                    Buffer.BlockCopy(bytes, start, raw, 0, (int)length);
                    layer.UInt8Values = raw;
                    break;

                default:
                    throw new TileFormatException(
                        $"Layer {layer.LayerId} uses unknown dtype code {layer.DtypeCode}.");
            }
        }

        private static void ValidateShape(TileAsset tile)
        {
            var expected = tile.StoredSize;
            foreach (var layer in tile.Layers)
            {
                if (layer.Rows != expected || layer.Cols != expected)
                {
                    throw new TileFormatException(
                        $"Layer {layer.LayerId} is {layer.Rows}x{layer.Cols} but the header declares "
                        + $"{tile.CoreCells} core + {tile.ApronCells} apron = {expected} per side.");
                }
            }
        }

        private static string ReadFixedString(BinaryReader reader, int byteCount)
        {
            var raw = reader.ReadBytes(byteCount);
            var end = 0;
            while (end < raw.Length && raw[end] != 0) end++;
            return Encoding.UTF8.GetString(raw, 0, end);
        }

        private static string Describe(byte[] magic)
        {
            var sb = new StringBuilder("0x");
            foreach (var b in magic) sb.Append(b.ToString("X2"));
            return sb.ToString();
        }
    }
}
