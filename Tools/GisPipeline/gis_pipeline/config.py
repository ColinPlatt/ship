"""Region + source-dataset configuration loading.

The pipeline is region-parameterised: nothing downstream of this module may
hardcode a region name, bounding box, or file path. Every region-specific
fact (anchor, CRS, extent, datum, source dataset) comes from
`config/regions.json`.
"""
from __future__ import annotations

import json
import math
from dataclasses import dataclass
from pathlib import Path
from typing import Dict, List, Optional

from pyproj import Transformer

REPO_ROOT = Path(__file__).resolve().parents[3]
GIS_PIPELINE_ROOT = Path(__file__).resolve().parents[1]
DEFAULT_CONFIG_PATH = GIS_PIPELINE_ROOT / "config" / "regions.json"


@dataclass(frozen=True)
class TargetCrs:
    epsg: int
    name: str
    horizontal_datum: str
    units: str
    justification: str


@dataclass(frozen=True)
class SourceDataset:
    dataset_id: str
    title: str
    provider: str
    publication_date: str
    protocol: str
    wcs_version: str
    wcs_base_url: str
    coverage_id: str
    native_resolution_deg: float
    native_resolution_approx_m: float
    native_horizontal_crs: str
    value_meaning: str
    vertical_datum_water: str
    vertical_datum_water_source: str
    vertical_datum_land: str
    vertical_datum_land_note: str
    licence: str
    licence_code_list_value: str
    usage_restrictions: List[str]
    attribution_text: str
    metadata_record_url: str
    uncertainty_class: int
    uncertainty_class_meaning: str


@dataclass(frozen=True)
class TileGridSpec:
    lod: int
    spacing_m: float
    core_cells: int
    apron_cells: int
    tiles_x: int
    tiles_y: int

    @property
    def full_cells(self) -> int:
        """Core cells plus one apron cell on each side."""
        return self.core_cells + 2 * self.apron_cells

    @property
    def core_extent_m(self) -> float:
        return self.core_cells * self.spacing_m


@dataclass(frozen=True)
class RegionConfig:
    region_id: str
    name: str
    role: str
    anchor_lat: float
    anchor_lon: float
    tide_datum: str
    tide_datum_note: str
    tiles: TileGridSpec
    fetch_margin_deg: float
    dataset_version: str
    source_dataset_id: str


@dataclass(frozen=True)
class ResolvedRegion:
    """A RegionConfig with its tile-grid origin resolved into the target CRS."""

    region: RegionConfig
    target_crs: TargetCrs
    dataset: SourceDataset
    anchor_x_m: float
    anchor_y_m: float
    origin_x_m: float  # SW corner (min X) of tile (0,0)'s CORE cell 0, excluding apron
    origin_y_m: float  # SW corner (min Y) of tile (0,0)'s CORE cell 0, excluding apron

    @property
    def total_extent_x_m(self) -> float:
        return self.region.tiles.tiles_x * self.region.tiles.core_extent_m

    @property
    def total_extent_y_m(self) -> float:
        return self.region.tiles.tiles_y * self.region.tiles.core_extent_m

    def tile_core_bounds_m(self, tx: int, ty: int):
        """(minX, minY, maxX, maxY) of a tile's 256x256 CORE (no apron), in target CRS metres."""
        spacing = self.region.tiles.spacing_m
        core = self.region.tiles.core_cells
        min_x = self.origin_x_m + tx * core * spacing
        min_y = self.origin_y_m + ty * core * spacing
        return (min_x, min_y, min_x + core * spacing, min_y + core * spacing)

    def tile_full_bounds_m(self, tx: int, ty: int):
        """(minX, minY, maxX, maxY) including the 1-cell apron on every side."""
        spacing = self.region.tiles.spacing_m
        apron = self.region.tiles.apron_cells
        cmin_x, cmin_y, cmax_x, cmax_y = self.tile_core_bounds_m(tx, ty)
        return (
            cmin_x - apron * spacing,
            cmin_y - apron * spacing,
            cmax_x + apron * spacing,
            cmax_y + apron * spacing,
        )


class PipelineConfig:
    def __init__(self, path: Path = DEFAULT_CONFIG_PATH):
        self.path = Path(path)
        with open(self.path, "r", encoding="utf-8") as f:
            self._raw = json.load(f)

        crs = self._raw["targetCrs"]
        self.target_crs = TargetCrs(
            epsg=crs["epsg"],
            name=crs["name"],
            horizontal_datum=crs["horizontalDatum"],
            units=crs["units"],
            justification=crs["justification"],
        )

        self.datasets: Dict[str, SourceDataset] = {}
        for ds_id, d in self._raw["datasets"].items():
            self.datasets[ds_id] = SourceDataset(
                dataset_id=ds_id,
                title=d["title"],
                provider=d["provider"],
                publication_date=d["publicationDate"],
                protocol=d["protocol"],
                wcs_version=d["wcsVersion"],
                wcs_base_url=d["wcsBaseUrl"],
                coverage_id=d["coverageId"],
                native_resolution_deg=d["nativeResolutionDeg"],
                native_resolution_approx_m=d["nativeResolutionApproxM"],
                native_horizontal_crs=d["nativeHorizontalCrs"],
                value_meaning=d["valueMeaning"],
                vertical_datum_water=d["verticalDatumWater"],
                vertical_datum_water_source=d["verticalDatumWaterSource"],
                vertical_datum_land=d["verticalDatumLand"],
                vertical_datum_land_note=d["verticalDatumLandNote"],
                licence=d["licence"],
                licence_code_list_value=d["licenceCodeListValue"],
                usage_restrictions=d["usageRestrictions"],
                attribution_text=d["attributionText"],
                metadata_record_url=d["metadataRecordUrl"],
                uncertainty_class=d["uncertaintyClass"],
                uncertainty_class_meaning=d["uncertaintyClassMeaning"],
            )

        self.regions: Dict[str, RegionConfig] = {}
        for r in self._raw["regions"]:
            tiles = r["tiles"]
            self.regions[r["id"]] = RegionConfig(
                region_id=r["id"],
                name=r["name"],
                role=r["role"],
                anchor_lat=r["anchor"]["lat"],
                anchor_lon=r["anchor"]["lon"],
                tide_datum=r["tideDatum"],
                tide_datum_note=r["tideDatumNote"],
                tiles=TileGridSpec(
                    lod=tiles["lod"],
                    spacing_m=tiles["spacingM"],
                    core_cells=tiles["coreCells"],
                    apron_cells=tiles["apronCells"],
                    tiles_x=tiles["tilesX"],
                    tiles_y=tiles["tilesY"],
                ),
                fetch_margin_deg=r["fetchMarginDeg"],
                dataset_version=r["datasetVersion"],
                source_dataset_id=r["sourceDatasetId"],
            )

    def region_ids(self) -> List[str]:
        return list(self.regions.keys())

    def resolve(self, region_id: str) -> ResolvedRegion:
        region = self.regions[region_id]
        dataset = self.datasets[region.source_dataset_id]

        transformer = Transformer.from_crs(
            "EPSG:4326", f"EPSG:{self.target_crs.epsg}", always_xy=True
        )
        anchor_x, anchor_y = transformer.transform(region.anchor_lon, region.anchor_lat)

        # Centre the tile grid on the anchor, then snap the SW origin down to
        # an exact multiple of the cell spacing so cell coordinates are clean
        # round numbers in the target CRS. This is a deterministic function of
        # (anchor, CRS, extent) -- not a separately-recorded assumption.
        spacing = region.tiles.spacing_m
        total_x = region.tiles.tiles_x * region.tiles.core_extent_m
        total_y = region.tiles.tiles_y * region.tiles.core_extent_m
        raw_origin_x = anchor_x - total_x / 2.0
        raw_origin_y = anchor_y - total_y / 2.0
        origin_x = math.floor(raw_origin_x / spacing) * spacing
        origin_y = math.floor(raw_origin_y / spacing) * spacing

        return ResolvedRegion(
            region=region,
            target_crs=self.target_crs,
            dataset=dataset,
            anchor_x_m=anchor_x,
            anchor_y_m=anchor_y,
            origin_x_m=origin_x,
            origin_y_m=origin_y,
        )
