"""Tile-grid geometry: world-coordinate sample grids and source bbox sizing.

Kept separate from tile_format.py (pure serialization) and encode.py
(orchestration) so the sampling-point math -- the part that has to be
*exactly* reproduced for two tiles to agree on a shared edge -- is in one
small, easily tested place.
"""
from __future__ import annotations

from typing import Tuple

import numpy as np
from pyproj import Transformer

from .config import ResolvedRegion


def tile_sample_grid_m(resolved: ResolvedRegion, tx: int, ty: int) -> Tuple[np.ndarray, np.ndarray]:
    """Return (X, Y) meshgrids of target-CRS metre coordinates for every
    sample point in tile (tx, ty), including its apron, shape
    (full_cells, full_cells). Row 0 = southmost, col 0 = westmost.

    This is a pure function of (resolved region, tx, ty) with no floating
    point accumulation across tiles -- each coordinate is computed directly
    from the tile's own core origin, so two tiles that are meant to share an
    edge compute that edge's world coordinates identically (not just
    approximately), which is what makes byte-identical shared-edge samples
    possible downstream.
    """
    spacing = resolved.region.tiles.spacing_m
    apron = resolved.region.tiles.apron_cells
    full = resolved.region.tiles.full_cells

    core_min_x, core_min_y, _, _ = resolved.tile_core_bounds_m(tx, ty)

    col_idx = np.arange(full, dtype=np.float64)
    row_idx = np.arange(full, dtype=np.float64)
    xs = core_min_x + (col_idx - apron) * spacing
    ys = core_min_y + (row_idx - apron) * spacing

    X, Y = np.meshgrid(xs, ys)  # X varies along columns, Y along rows; shape (full, full)
    return X, Y


def project_to_lonlat(resolved: ResolvedRegion, x_m: np.ndarray, y_m: np.ndarray):
    transformer = Transformer.from_crs(
        f"EPSG:{resolved.target_crs.epsg}", "EPSG:4326", always_xy=True
    )
    lon, lat = transformer.transform(x_m, y_m)
    return np.asarray(lon), np.asarray(lat)


def region_fetch_bbox_lonlat(resolved: ResolvedRegion):
    """WGS84 (min_lat, max_lat, min_lon, max_lon) bounding box that covers
    every tile in the region (including apron cells), plus the configured
    fetch margin. Corners of the projected bbox are inverse-projected and
    min/maxed rather than assumed axis-aligned in lon/lat, since a projected
    CRS grid is not exactly axis aligned with a geographic one."""
    tiles = resolved.region.tiles
    min_x = resolved.origin_x_m - tiles.apron_cells * tiles.spacing_m
    min_y = resolved.origin_y_m - tiles.apron_cells * tiles.spacing_m
    max_x = resolved.origin_x_m + resolved.total_extent_x_m + tiles.apron_cells * tiles.spacing_m
    max_y = resolved.origin_y_m + resolved.total_extent_y_m + tiles.apron_cells * tiles.spacing_m

    corners_x = np.array([min_x, min_x, max_x, max_x])
    corners_y = np.array([min_y, max_y, min_y, max_y])
    lon, lat = project_to_lonlat(resolved, corners_x, corners_y)

    margin = resolved.region.fetch_margin_deg
    min_lat = float(np.min(lat)) - margin
    max_lat = float(np.max(lat)) + margin
    min_lon = float(np.min(lon)) - margin
    max_lon = float(np.max(lon)) + margin
    return min_lat, max_lat, min_lon, max_lon
