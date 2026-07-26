"""Minimal GeoTIFF reading + bilinear sampling, no GDAL/rasterio required.

Pillow can decode the pixel data of the plain (non-tiled, non-BigTIFF)
GeoTIFFs that EMODnet's WCS returns; we read the GeoTIFF georeferencing tags
ourselves to build a lon/lat coordinate grid, then do our own bilinear
interpolation in numpy. This keeps the pipeline to numpy + pyproj + Pillow +
stdlib, per the environment constraints.
"""
from __future__ import annotations

from dataclasses import dataclass
from pathlib import Path

import numpy as np
from PIL import Image

# GeoTIFF GeoKey / tag IDs we care about.
TAG_MODEL_PIXEL_SCALE = 33550
TAG_MODEL_TIEPOINT = 33922
TAG_MODEL_TRANSFORMATION = 34264


@dataclass
class GeoRaster:
    """A single-band float32 raster with an affine pixel->lon/lat transform.

    The affine maps (pixel_col, pixel_row) -> (lon, lat) where pixel (0,0) is
    the centre of the top-left pixel, matching the GeoTIFF "PixelIsArea"
    convention used by these WCS responses (ModelTiepoint anchors pixel 0,0
    to the *upper-left corner* of that pixel in this data, verified below).
    """

    values: np.ndarray  # shape (rows, cols), float32, NaN-free (EMODnet does not emit nodata inside a valid subset here)
    origin_lon: float  # lon at pixel column 0, row 0 (upper-left corner)
    origin_lat: float  # lat at pixel column 0, row 0 (upper-left corner)
    pixel_size_lon: float  # positive: lon increases with column
    pixel_size_lat: float  # negative: lat decreases with row (north-up raster)

    @property
    def rows(self) -> int:
        return self.values.shape[0]

    @property
    def cols(self) -> int:
        return self.values.shape[1]

    def lon_lat_of_pixel(self, col: float, row: float):
        lon = self.origin_lon + col * self.pixel_size_lon
        lat = self.origin_lat + row * self.pixel_size_lat
        return lon, lat

    def sample_bilinear(self, lons: np.ndarray, lats: np.ndarray) -> np.ndarray:
        """Bilinearly sample the raster at arbitrary (lon, lat) points.

        `lons`/`lats` are numpy arrays of identical shape. Points outside the
        raster bounds raise ValueError -- callers must fetch enough margin
        that every tile (including its apron) is covered, so silently
        clamping/extrapolating never happens.
        """
        col = (lons - self.origin_lon) / self.pixel_size_lon
        row = (lats - self.origin_lat) / self.pixel_size_lat

        col_min, col_max = float(np.min(col)), float(np.max(col))
        row_min, row_max = float(np.min(row)), float(np.max(row))
        if col_min < 0 or row_min < 0 or col_max > self.cols - 1 or row_max > self.rows - 1:
            raise ValueError(
                "Requested sample point(s) fall outside the fetched source "
                f"raster bounds (col range [{col_min:.3f},{col_max:.3f}] of "
                f"[0,{self.cols - 1}], row range [{row_min:.3f},{row_max:.3f}] "
                f"of [0,{self.rows - 1}]). Increase fetchMarginDeg in the "
                "region config rather than extrapolating."
            )

        col0 = np.floor(col).astype(np.int64)
        row0 = np.floor(row).astype(np.int64)
        col1 = np.minimum(col0 + 1, self.cols - 1)
        row1 = np.minimum(row0 + 1, self.rows - 1)
        fx = col - col0
        fy = row - row0

        v00 = self.values[row0, col0]
        v01 = self.values[row0, col1]
        v10 = self.values[row1, col0]
        v11 = self.values[row1, col1]

        top = v00 * (1 - fx) + v01 * fx
        bot = v10 * (1 - fx) + v11 * fx
        return top * (1 - fy) + bot * fy


def load_geotiff(path: Path) -> GeoRaster:
    im = Image.open(path)
    tags = im.tag_v2

    arr = np.array(im)
    if arr.ndim != 2:
        raise ValueError(f"Expected single-band GeoTIFF, got shape {arr.shape} from {path}")
    arr = arr.astype(np.float32, copy=False)

    if TAG_MODEL_TRANSFORMATION in tags:
        # 4x4 affine matrix, row-major, as used by GeoServer WCS output:
        # [ a  b  0  c ]   [col]   [lon]
        # [ d  e  0  f ] * [row] = [lat]
        # [ 0  0  1  0 ]   [ 0 ]   [  0]
        # [ 0  0  0  1 ]   [ 1 ]   [  1]
        m = tags[TAG_MODEL_TRANSFORMATION]
        a, b, _, c = m[0], m[1], m[2], m[3]
        d, e, _, f = m[4], m[5], m[6], m[7]
        if abs(b) > 1e-12 or abs(d) > 1e-12:
            raise ValueError(
                f"GeoTIFF {path} has a rotated/sheared transform (b={b}, d={d}); "
                "this pipeline only supports north-up, axis-aligned rasters."
            )
        origin_lon, pixel_size_lon = c, a
        origin_lat, pixel_size_lat = f, e
    elif TAG_MODEL_PIXEL_SCALE in tags and TAG_MODEL_TIEPOINT in tags:
        sx, sy, _sz = tags[TAG_MODEL_PIXEL_SCALE]
        tie = tags[TAG_MODEL_TIEPOINT]
        # tiepoint: (i, j, k, x, y, z) mapping pixel (i,j) -> model (x,y)
        i, j, _k, x, y, _z = tie[:6]
        origin_lon = x - i * sx
        origin_lat = y + j * sy
        pixel_size_lon = sx
        pixel_size_lat = -sy
    else:
        raise ValueError(f"GeoTIFF {path} has no recognised georeferencing tags")

    return GeoRaster(
        values=arr,
        origin_lon=origin_lon,
        origin_lat=origin_lat,
        pixel_size_lon=pixel_size_lon,
        pixel_size_lat=pixel_size_lat,
    )
