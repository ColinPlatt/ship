"""Pipeline orchestration: config -> fetch source raster -> sample -> quantize
-> write binary tiles + region manifest.

Run as:
    python -m gis_pipeline.encode --region lorient
    python -m gis_pipeline.encode --region brest
    python -m gis_pipeline.encode --all
"""
from __future__ import annotations

import argparse
import hashlib
import json
import sys
from pathlib import Path

import numpy as np

from .config import GIS_PIPELINE_ROOT, PipelineConfig, ResolvedRegion
from .raster import GeoRaster, load_geotiff
from .sources import emodnet
from .tile_format import (
    LAYER_TYPE_ELEVATION_CM,
    LAYER_TYPE_WATER_MASK,
    DTYPE_INT16,
    DTYPE_UINT8,
    LayerEntry,
    Tile,
    TileHeader,
    encode_tile,
)
from .tiling import project_to_lonlat, region_fetch_bbox_lonlat, tile_sample_grid_m

OUT_DIR = GIS_PIPELINE_ROOT / "out"
TILES_DIR = OUT_DIR / "tiles"

# Elevation is quantized to signed int16 centimetres: +/-327.68 m. Coastal
# Brittany (land + shelf bathymetry) fits comfortably inside that range; if a
# future region does not, this must be caught, not silently clipped.
ELEVATION_CM_MIN = -32768
ELEVATION_CM_MAX = 32767


def fetch_source_raster(resolved: ResolvedRegion) -> GeoRaster:
    dataset = resolved.dataset
    min_lat, max_lat, min_lon, max_lon = region_fetch_bbox_lonlat(resolved)
    print(
        f"[fetch] {resolved.region.region_id}: requesting {dataset.coverage_id} "
        f"lat=({min_lat:.5f},{max_lat:.5f}) lon=({min_lon:.5f},{max_lon:.5f})"
    )
    tif_path = emodnet.fetch_coverage_geotiff(dataset, min_lat, max_lat, min_lon, max_lon)
    print(f"[fetch] cached at {tif_path}")
    return load_geotiff(tif_path)


def build_tile(
    resolved: ResolvedRegion,
    raster: GeoRaster,
    tx: int,
    ty: int,
) -> Tile:
    region = resolved.region
    X, Y = tile_sample_grid_m(resolved, tx, ty)
    lon, lat = project_to_lonlat(resolved, X, Y)

    elevation_m = raster.sample_bilinear(lon, lat)
    elevation_cm_f = np.round(elevation_m.astype(np.float64) * 100.0)
    if np.any(elevation_cm_f < ELEVATION_CM_MIN) or np.any(elevation_cm_f > ELEVATION_CM_MAX):
        raise ValueError(
            f"Tile ({tx},{ty}) of region {region.region_id} has elevation outside "
            f"the int16-centimetre range [{ELEVATION_CM_MIN},{ELEVATION_CM_MAX}]: "
            f"min={elevation_cm_f.min()} max={elevation_cm_f.max()}"
        )
    elevation_cm = elevation_cm_f.astype(np.int16)

    water_mask = (elevation_cm < 0).astype(np.uint8)

    full = region.tiles.full_cells
    dataset = resolved.dataset

    header = TileHeader(
        dataset_version=region.dataset_version,
        region_id=region.region_id,
        lod=region.tiles.lod,
        tile_x=tx,
        tile_y=ty,
        anchor_lat=region.anchor_lat,
        anchor_lon=region.anchor_lon,
        crs_epsg=resolved.target_crs.epsg,
        horizontal_datum=resolved.target_crs.horizontal_datum,
        origin_x_m=resolved.tile_core_bounds_m(tx, ty)[0],
        origin_y_m=resolved.tile_core_bounds_m(tx, ty)[1],
        cell_spacing_m=region.tiles.spacing_m,
        core_cells=region.tiles.core_cells,
        apron_cells=region.tiles.apron_cells,
        vertical_datum_water=dataset.vertical_datum_water,
        vertical_datum_land=dataset.vertical_datum_land,
        tide_datum=region.tide_datum,
        attribution_ids=[dataset.dataset_id],
    )

    layers = [
        LayerEntry(
            layer_id=0,
            layer_type=LAYER_TYPE_ELEVATION_CM,
            dtype_code=DTYPE_INT16,
            rows=full,
            cols=full,
            uncertainty_class=dataset.uncertainty_class,
            source_dataset_id=dataset.dataset_id,
            data=elevation_cm,
        ),
        LayerEntry(
            layer_id=1,
            layer_type=LAYER_TYPE_WATER_MASK,
            dtype_code=DTYPE_UINT8,
            rows=full,
            cols=full,
            uncertainty_class=dataset.uncertainty_class,
            source_dataset_id=dataset.dataset_id,
            data=water_mask,
        ),
    ]

    return Tile(header=header, layers=layers)


def encode_region(config: PipelineConfig, region_id: str, out_dir: Path = TILES_DIR) -> dict:
    resolved = config.resolve(region_id)
    raster = fetch_source_raster(resolved)

    region_dir = out_dir / region_id / str(resolved.region.tiles.lod)
    region_dir.mkdir(parents=True, exist_ok=True)

    tile_records = []
    tiles = resolved.region.tiles
    for ty in range(tiles.tiles_y):
        for tx in range(tiles.tiles_x):
            tile = build_tile(resolved, raster, tx, ty)
            data = encode_tile(tile)
            tile_path = region_dir / f"tile_{tx}_{ty}.bin"
            tile_path.write_bytes(data)
            sha256 = hashlib.sha256(data).hexdigest()
            bounds = resolved.tile_core_bounds_m(tx, ty)
            try:
                rel_path = str(tile_path.relative_to(GIS_PIPELINE_ROOT))
            except ValueError:
                rel_path = str(tile_path)
            tile_records.append(
                {
                    "x": tx,
                    "y": ty,
                    "path": rel_path,
                    "byteLength": len(data),
                    "sha256": sha256,
                    "coreBoundsM": {
                        "minX": bounds[0],
                        "minY": bounds[1],
                        "maxX": bounds[2],
                        "maxY": bounds[3],
                    },
                }
            )
            print(f"[encode] {region_id} tile ({tx},{ty}) -> {tile_path.name} ({len(data)} bytes) sha256={sha256[:12]}")

    manifest = {
        "schemaVersion": 1,
        "regionId": region_id,
        "regionName": resolved.region.name,
        "role": resolved.region.role,
        "datasetVersion": resolved.region.dataset_version,
        "sourceDatasetId": resolved.region.source_dataset_id,
        "sourceAttribution": resolved.dataset.attribution_text,
        "sourceLicence": resolved.dataset.licence,
        "sourceUsageRestrictions": resolved.dataset.usage_restrictions,
        "targetCrs": {
            "epsg": resolved.target_crs.epsg,
            "name": resolved.target_crs.name,
            "horizontalDatum": resolved.target_crs.horizontal_datum,
        },
        "verticalDatumWater": resolved.dataset.vertical_datum_water,
        "verticalDatumLand": resolved.dataset.vertical_datum_land,
        "tideDatum": resolved.region.tide_datum,
        "tideDatumNote": resolved.region.tide_datum_note,
        "anchor": {"lat": resolved.region.anchor_lat, "lon": resolved.region.anchor_lon},
        "originM": {"x": resolved.origin_x_m, "y": resolved.origin_y_m},
        "tileGrid": {
            "lod": tiles.lod,
            "spacingM": tiles.spacing_m,
            "coreCells": tiles.core_cells,
            "apronCells": tiles.apron_cells,
            "tilesX": tiles.tiles_x,
            "tilesY": tiles.tiles_y,
        },
        "uncertaintyClass": resolved.dataset.uncertainty_class,
        "uncertaintyClassMeaning": resolved.dataset.uncertainty_class_meaning,
        "tiles": tile_records,
    }
    manifest_path = region_dir / "manifest.json"
    manifest_path.write_text(json.dumps(manifest, indent=2), encoding="utf-8")
    print(f"[encode] wrote manifest {manifest_path}")
    return manifest


def main(argv=None):
    parser = argparse.ArgumentParser(description="Encode region tiles from live bathymetry sources.")
    parser.add_argument("--region", help="Region id from config/regions.json")
    parser.add_argument("--all", action="store_true", help="Encode every configured region")
    parser.add_argument("--config", default=None, help="Path to regions.json (default: config/regions.json)")
    args = parser.parse_args(argv)

    config = PipelineConfig(args.config) if args.config else PipelineConfig()

    if args.all:
        region_ids = config.region_ids()
    elif args.region:
        region_ids = [args.region]
    else:
        parser.error("Specify --region <id> or --all")
        return 2

    for rid in region_ids:
        print(f"=== Encoding region '{rid}' ===")
        encode_region(config, rid)
    return 0


if __name__ == "__main__":
    sys.exit(main())
