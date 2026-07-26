"""Tile decoder + validator.

`decode_tile` in tile_format.py already verifies the content hash on every
load (structural corruption is caught there). This module adds the
higher-level checks: directory/manifest consistency and the PLAN.md section
4 requirement that "shared-edge ownership and quantization must produce
identical edge samples" between neighbouring tiles.

Run as:
    python -m gis_pipeline.decode --region lorient
    python -m gis_pipeline.decode --tile out/tiles/lorient/0/tile_0_0.bin
"""
from __future__ import annotations

import argparse
import json
import sys
from pathlib import Path
from typing import Dict, Tuple

import numpy as np

from .config import GIS_PIPELINE_ROOT
from .tile_format import LAYER_TYPE_ELEVATION_CM, LAYER_TYPE_WATER_MASK, Tile, decode_tile

TILES_DIR = GIS_PIPELINE_ROOT / "out" / "tiles"


class ValidationError(RuntimeError):
    pass


def load_tile(path: Path) -> Tile:
    data = Path(path).read_bytes()
    return decode_tile(data)  # raises on bad magic/schema/hash


def validate_tile_structure(tile: Tile, expected_tx: int = None, expected_ty: int = None) -> None:
    h = tile.header
    full = h.core_cells + 2 * h.apron_cells
    for layer in tile.layers:
        if layer.rows != full or layer.cols != full:
            raise ValidationError(
                f"Layer {layer.layer_id} shape ({layer.rows},{layer.cols}) != expected ({full},{full})"
            )
        if layer.data.shape != (full, full):
            raise ValidationError(f"Layer {layer.layer_id} array shape mismatch")
    if expected_tx is not None and h.tile_x != expected_tx:
        raise ValidationError(f"tile_x {h.tile_x} != expected {expected_tx}")
    if expected_ty is not None and h.tile_y != expected_ty:
        raise ValidationError(f"tile_y {h.tile_y} != expected {expected_ty}")


def load_region_tiles(region_id: str, lod: int = 0, tiles_dir: Path = TILES_DIR) -> Dict[Tuple[int, int], Tile]:
    region_dir = tiles_dir / region_id / str(lod)
    manifest_path = region_dir / "manifest.json"
    if not manifest_path.exists():
        raise FileNotFoundError(f"No manifest at {manifest_path}; run encode.py first")
    manifest = json.loads(manifest_path.read_text(encoding="utf-8"))
    tiles: Dict[Tuple[int, int], Tile] = {}
    for rec in manifest["tiles"]:
        path = GIS_PIPELINE_ROOT / rec["path"]
        tile = load_tile(path)
        validate_tile_structure(tile, expected_tx=rec["x"], expected_ty=rec["y"])
        tiles[(rec["x"], rec["y"])] = tile
    return tiles


def check_shared_edges(tiles: Dict[Tuple[int, int], Tile]) -> Tuple[int, list]:
    """Compare every east/west and north/south shared edge (apron-vs-core)
    between adjacent tiles for exact equality, for every layer.

    Returns (num_edge_pairs_checked, list_of_mismatch_descriptions).
    """
    mismatches = []
    checked = 0

    def compare(a: Tile, b: Tile, a_slice, b_slice, desc: str):
        nonlocal checked
        for la in a.layers:
            lb = b.layer(la.layer_type)
            av = la.data[a_slice]
            bv = lb.data[b_slice]
            checked_local = True
            if not np.array_equal(av, bv):
                mismatches.append(
                    f"{desc} layer_type={la.layer_type}: NOT equal "
                    f"(max abs diff={int(np.max(np.abs(av.astype(np.int64) - bv.astype(np.int64))))})"
                )
        checked += 1

    for (tx, ty), tile in tiles.items():
        # East neighbour: this tile's east apron column should equal the
        # neighbour's west core column (and vice versa for the neighbour's
        # west apron vs this tile's east core column).
        east = tiles.get((tx + 1, ty))
        if east is not None:
            apron = tile.header.apron_cells
            full = tile.full_cells
            # this tile's last column (east apron) vs east tile's first core column
            compare(
                tile,
                east,
                (slice(None), full - 1),
                (slice(None), apron),
                f"tile({tx},{ty}).east_apron vs tile({tx+1},{ty}).west_core",
            )
            # this tile's last core column vs east tile's west apron column
            compare(
                tile,
                east,
                (slice(None), full - 1 - apron),
                (slice(None), 0),
                f"tile({tx},{ty}).east_core vs tile({tx+1},{ty}).west_apron",
            )

        north = tiles.get((tx, ty + 1))
        if north is not None:
            apron = tile.header.apron_cells
            full = tile.full_cells
            compare(
                tile,
                north,
                (full - 1, slice(None)),
                (apron, slice(None)),
                f"tile({tx},{ty}).north_apron vs tile({tx},{ty+1}).south_core",
            )
            compare(
                tile,
                north,
                (full - 1 - apron, slice(None)),
                (0, slice(None)),
                f"tile({tx},{ty}).north_core vs tile({tx},{ty+1}).south_apron",
            )

    return checked, mismatches


def main(argv=None):
    parser = argparse.ArgumentParser(description="Decode and validate encoded tiles.")
    parser.add_argument("--region", help="Region id (validates all tiles + shared edges)")
    parser.add_argument("--lod", type=int, default=0)
    parser.add_argument("--tile", help="Path to a single tile file to decode and print header for")
    args = parser.parse_args(argv)

    if args.tile:
        tile = load_tile(Path(args.tile))
        validate_tile_structure(tile)
        print(json.dumps(_header_summary(tile), indent=2))
        return 0

    if args.region:
        tiles = load_region_tiles(args.region, lod=args.lod)
        print(f"Loaded and hash-verified {len(tiles)} tiles for region '{args.region}' lod {args.lod}")
        checked, mismatches = check_shared_edges(tiles)
        print(f"Checked {checked} tile-neighbour edge pairs")
        if mismatches:
            print(f"FAIL: {len(mismatches)} shared-edge mismatches:")
            for m in mismatches:
                print("  -", m)
            return 1
        print("PASS: all shared edges are byte-identical between neighbouring tiles")
        return 0

    parser.error("Specify --region <id> or --tile <path>")
    return 2


def _header_summary(tile: Tile) -> dict:
    h = tile.header
    return {
        "datasetVersion": h.dataset_version,
        "regionId": h.region_id,
        "lod": h.lod,
        "tileX": h.tile_x,
        "tileY": h.tile_y,
        "anchor": {"lat": h.anchor_lat, "lon": h.anchor_lon},
        "crsEpsg": h.crs_epsg,
        "horizontalDatum": h.horizontal_datum,
        "originM": {"x": h.origin_x_m, "y": h.origin_y_m},
        "cellSpacingM": h.cell_spacing_m,
        "coreCells": h.core_cells,
        "apronCells": h.apron_cells,
        "verticalDatumWater": h.vertical_datum_water,
        "verticalDatumLand": h.vertical_datum_land,
        "tideDatum": h.tide_datum,
        "attributionIds": h.attribution_ids,
        "layers": [
            {
                "layerId": l.layer_id,
                "layerType": l.layer_type,
                "dtypeCode": l.dtype_code,
                "shape": [l.rows, l.cols],
                "uncertaintyClass": l.uncertainty_class,
                "sourceDatasetId": l.source_dataset_id,
                "min": float(np.min(l.data)),
                "max": float(np.max(l.data)),
            }
            for l in tile.layers
        ],
    }


if __name__ == "__main__":
    sys.exit(main())
