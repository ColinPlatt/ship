"""Binary tile format: encode/decode.

Implements PLAN.md section 4 "Binary layout" and section 5's requirement
that elevation is a single signed representation covering both land and
seabed, decoded to signed integer centimetres, with shared-edge apron
samples that must be exactly equal between neighbouring tiles.

Layout (all multi-byte fields little-endian, struct format strings use '<'
so there is never platform-dependent alignment padding):

    FixedHeader
    attribution ids           : attributionCount * 32s
    layer directory entries   : layerCount * LayerDirEntry
    contentHash                : 32s  (SHA-256 over every byte of the file
                                        with this field's 32 bytes zeroed)
    layer payloads             : raw arrays, back to back, row-major,
                                  offsets/lengths given in the directory

Tile grid convention (must match `config.py` / `tiling.py`):
    Row 0   = southmost row (min Y in the target CRS), row increases north.
    Col 0   = westmost column (min X in the target CRS), col increases east.
    Grid is `core_cells + 2*apron_cells` on each side (apron_cells per edge,
    both edges), i.e. one shared/apron cell around the 256x256 authoritative
    core as PLAN.md section 4 specifies.
"""
from __future__ import annotations

import hashlib
import struct
from dataclasses import dataclass, field
from typing import Dict, List, Optional

import numpy as np

MAGIC = b"SGTL"
SCHEMA_VERSION = 1

LAYER_TYPE_ELEVATION_CM = 1
LAYER_TYPE_WATER_MASK = 2

DTYPE_INT16 = 1
DTYPE_UINT8 = 2

_DTYPE_TO_NUMPY = {
    DTYPE_INT16: np.dtype("<i2"),
    DTYPE_UINT8: np.dtype("u1"),
}

STR32 = 32
STR16 = 16

FIXED_HEADER_FMT = (
    "<"
    "4s"  # magic
    "H"  # schemaVersion
    "32s"  # datasetVersion
    "16s"  # regionId
    "B"  # lod
    "i"  # tileX
    "i"  # tileY
    "d"  # anchorLat (region anchor, degrees, WGS84)
    "d"  # anchorLon
    "I"  # crsEpsg
    "16s"  # horizontalDatum
    "d"  # originXm (tile core SW corner X, target CRS metres)
    "d"  # originYm (tile core SW corner Y, target CRS metres)
    "f"  # cellSpacingM
    "H"  # coreCells
    "B"  # apronCells
    "16s"  # verticalDatumWater
    "32s"  # verticalDatumLand
    "32s"  # tideDatum
    "H"  # layerCount
    "B"  # attributionCount
)
FIXED_HEADER_SIZE = struct.calcsize(FIXED_HEADER_FMT)

LAYER_DIR_ENTRY_FMT = "<HBBHHIIB32s"
LAYER_DIR_ENTRY_SIZE = struct.calcsize(LAYER_DIR_ENTRY_FMT)

CONTENT_HASH_SIZE = 32


def _pack_str(s: str, n: int) -> bytes:
    b = s.encode("utf-8")
    if len(b) > n:
        raise ValueError(f"String {s!r} exceeds fixed field width {n}")
    return b + b"\x00" * (n - len(b))


def _unpack_str(b: bytes) -> str:
    return b.split(b"\x00", 1)[0].decode("utf-8")


@dataclass
class LayerEntry:
    layer_id: int
    layer_type: int
    dtype_code: int
    rows: int
    cols: int
    uncertainty_class: int
    source_dataset_id: str
    data: np.ndarray  # shape (rows, cols)


@dataclass
class TileHeader:
    dataset_version: str
    region_id: str
    lod: int
    tile_x: int
    tile_y: int
    anchor_lat: float
    anchor_lon: float
    crs_epsg: int
    horizontal_datum: str
    origin_x_m: float
    origin_y_m: float
    cell_spacing_m: float
    core_cells: int
    apron_cells: int
    vertical_datum_water: str
    vertical_datum_land: str
    tide_datum: str
    attribution_ids: List[str]


@dataclass
class Tile:
    header: TileHeader
    layers: List[LayerEntry]

    def layer(self, layer_type: int) -> LayerEntry:
        for l in self.layers:
            if l.layer_type == layer_type:
                return l
        raise KeyError(f"Tile has no layer of type {layer_type}")

    @property
    def full_cells(self) -> int:
        return self.header.core_cells + 2 * self.header.apron_cells


def encode_tile(tile: Tile) -> bytes:
    """Serialize a Tile to bytes. Deterministic: identical Tile content
    (including numpy array bytes) always produces byte-identical output."""
    h = tile.header

    fixed = struct.pack(
        FIXED_HEADER_FMT,
        MAGIC,
        SCHEMA_VERSION,
        _pack_str(h.dataset_version, STR32),
        _pack_str(h.region_id, STR16),
        h.lod,
        h.tile_x,
        h.tile_y,
        h.anchor_lat,
        h.anchor_lon,
        h.crs_epsg,
        _pack_str(h.horizontal_datum, STR16),
        h.origin_x_m,
        h.origin_y_m,
        h.cell_spacing_m,
        h.core_cells,
        h.apron_cells,
        _pack_str(h.vertical_datum_water, STR16),
        _pack_str(h.vertical_datum_land, STR32),
        _pack_str(h.tide_datum, STR32),
        len(tile.layers),
        len(h.attribution_ids),
    )

    attribution_bytes = b"".join(_pack_str(a, STR32) for a in h.attribution_ids)

    # Compute payload offsets: payload begins right after
    # fixed header + attribution ids + layer directory + content hash.
    dir_size = len(tile.layers) * LAYER_DIR_ENTRY_SIZE
    payload_start = FIXED_HEADER_SIZE + len(attribution_bytes) + dir_size + CONTENT_HASH_SIZE

    dir_entries = b""
    payloads = b""
    offset = payload_start
    for layer in tile.layers:
        np_dtype = _DTYPE_TO_NUMPY[layer.dtype_code]
        arr = np.ascontiguousarray(layer.data.astype(np_dtype))
        expected_shape = (layer.rows, layer.cols)
        if arr.shape != expected_shape:
            raise ValueError(f"Layer {layer.layer_id} shape {arr.shape} != {expected_shape}")
        payload_bytes = arr.tobytes(order="C")
        dir_entries += struct.pack(
            LAYER_DIR_ENTRY_FMT,
            layer.layer_id,
            layer.layer_type,
            layer.dtype_code,
            layer.rows,
            layer.cols,
            offset,
            len(payload_bytes),
            layer.uncertainty_class,
            _pack_str(layer.source_dataset_id, STR32),
        )
        payloads += payload_bytes
        offset += len(payload_bytes)

    hash_placeholder = b"\x00" * CONTENT_HASH_SIZE
    body_without_hash = fixed + attribution_bytes + dir_entries + hash_placeholder + payloads
    digest = hashlib.sha256(body_without_hash).digest()

    final = fixed + attribution_bytes + dir_entries + digest + payloads
    assert len(final) == len(body_without_hash)
    return final


def decode_tile(data: bytes) -> Tile:
    if len(data) < FIXED_HEADER_SIZE:
        raise ValueError("Tile data too short for fixed header")

    fixed = struct.unpack(FIXED_HEADER_FMT, data[:FIXED_HEADER_SIZE])
    (
        magic,
        schema_version,
        dataset_version,
        region_id,
        lod,
        tile_x,
        tile_y,
        anchor_lat,
        anchor_lon,
        crs_epsg,
        horizontal_datum,
        origin_x_m,
        origin_y_m,
        cell_spacing_m,
        core_cells,
        apron_cells,
        vertical_datum_water,
        vertical_datum_land,
        tide_datum,
        layer_count,
        attribution_count,
    ) = fixed

    if magic != MAGIC:
        raise ValueError(f"Bad magic: {magic!r} (expected {MAGIC!r})")
    if schema_version != SCHEMA_VERSION:
        raise ValueError(f"Unsupported schema version {schema_version} (expected {SCHEMA_VERSION})")

    pos = FIXED_HEADER_SIZE
    attribution_ids = []
    for _ in range(attribution_count):
        attribution_ids.append(_unpack_str(data[pos : pos + STR32]))
        pos += STR32

    layer_specs = []
    for _ in range(layer_count):
        entry = struct.unpack(LAYER_DIR_ENTRY_FMT, data[pos : pos + LAYER_DIR_ENTRY_SIZE])
        pos += LAYER_DIR_ENTRY_SIZE
        (
            layer_id,
            layer_type,
            dtype_code,
            rows,
            cols,
            payload_offset,
            payload_length,
            uncertainty_class,
            source_dataset_id_b,
        ) = entry
        layer_specs.append(
            dict(
                layer_id=layer_id,
                layer_type=layer_type,
                dtype_code=dtype_code,
                rows=rows,
                cols=cols,
                payload_offset=payload_offset,
                payload_length=payload_length,
                uncertainty_class=uncertainty_class,
                source_dataset_id=_unpack_str(source_dataset_id_b),
            )
        )

    stored_hash = data[pos : pos + CONTENT_HASH_SIZE]
    pos += CONTENT_HASH_SIZE

    recomputed = bytearray(data)
    hash_field_start = FIXED_HEADER_SIZE + STR32 * attribution_count + LAYER_DIR_ENTRY_SIZE * layer_count
    recomputed[hash_field_start : hash_field_start + CONTENT_HASH_SIZE] = b"\x00" * CONTENT_HASH_SIZE
    actual_hash = hashlib.sha256(bytes(recomputed)).digest()
    if actual_hash != stored_hash:
        raise ValueError(
            f"Content hash mismatch: file claims {stored_hash.hex()}, "
            f"recomputed {actual_hash.hex()}. Tile data is corrupt or was hand-edited."
        )

    layers = []
    for spec in layer_specs:
        np_dtype = _DTYPE_TO_NUMPY[spec["dtype_code"]]
        raw = data[spec["payload_offset"] : spec["payload_offset"] + spec["payload_length"]]
        arr = np.frombuffer(raw, dtype=np_dtype).reshape(spec["rows"], spec["cols"])
        layers.append(
            LayerEntry(
                layer_id=spec["layer_id"],
                layer_type=spec["layer_type"],
                dtype_code=spec["dtype_code"],
                rows=spec["rows"],
                cols=spec["cols"],
                uncertainty_class=spec["uncertainty_class"],
                source_dataset_id=spec["source_dataset_id"],
                data=arr,
            )
        )

    header = TileHeader(
        dataset_version=_unpack_str(dataset_version),
        region_id=_unpack_str(region_id),
        lod=lod,
        tile_x=tile_x,
        tile_y=tile_y,
        anchor_lat=anchor_lat,
        anchor_lon=anchor_lon,
        crs_epsg=crs_epsg,
        horizontal_datum=_unpack_str(horizontal_datum),
        origin_x_m=origin_x_m,
        origin_y_m=origin_y_m,
        cell_spacing_m=cell_spacing_m,
        core_cells=core_cells,
        apron_cells=apron_cells,
        vertical_datum_water=_unpack_str(vertical_datum_water),
        vertical_datum_land=_unpack_str(vertical_datum_land),
        tide_datum=_unpack_str(tide_datum),
        attribution_ids=attribution_ids,
    )
    return Tile(header=header, layers=layers)
