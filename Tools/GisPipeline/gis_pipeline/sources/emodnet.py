"""EMODnet Bathymetry WCS fetcher, with on-disk response caching.

Discovers the coverage via GetCapabilities/DescribeCoverage rather than
guessing a layer/coverage id, then fetches a GeoTIFF subset for a region's
bounding box. Every network response is cached to disk (raw bytes + a
sidecar describing exactly how it was requested) so the pipeline is
re-runnable offline once the cache is warm.
"""
from __future__ import annotations

import hashlib
import json
import re
import urllib.request
import urllib.error
from pathlib import Path
from typing import List

from ..config import GIS_PIPELINE_ROOT, SourceDataset

USER_AGENT = "ship-gis-pipeline/0.1 (offline preprocessing tool; contact: colin@numerate.tech)"
CACHE_DIR = GIS_PIPELINE_ROOT / "out" / "cache"


class SourceFetchError(RuntimeError):
    """Raised when a live geodata service does not return what we expected.

    Deliberately not caught silently anywhere -- callers must surface this to
    the user rather than falling back to synthetic data.
    """


def _http_get(url: str, timeout: int = 60) -> bytes:
    req = urllib.request.Request(url, headers={"User-Agent": USER_AGENT})
    try:
        with urllib.request.urlopen(req, timeout=timeout) as resp:
            body = resp.read()
            status = resp.status
    except urllib.error.HTTPError as e:
        body = e.read()
        raise SourceFetchError(
            f"HTTP {e.code} from {url}\nBody (first 2000 bytes): {body[:2000]!r}"
        ) from e
    except urllib.error.URLError as e:
        raise SourceFetchError(f"Network error fetching {url}: {e}") from e

    if status != 200:
        raise SourceFetchError(f"HTTP {status} from {url}\nBody: {body[:2000]!r}")
    return body


def get_capabilities(dataset: SourceDataset) -> str:
    """Fetch and cache raw WCS GetCapabilities XML. Used to discover coverage IDs."""
    url = f"{dataset.wcs_base_url}?service=WCS&version={dataset.wcs_version}&request=GetCapabilities"
    return _cached_text_fetch(url, CACHE_DIR / f"{dataset.dataset_id}_get_capabilities.xml")


def describe_coverage(dataset: SourceDataset) -> str:
    url = (
        f"{dataset.wcs_base_url}?service=WCS&version={dataset.wcs_version}"
        f"&request=DescribeCoverage&coverageId={dataset.coverage_id}"
    )
    return _cached_text_fetch(
        url, CACHE_DIR / f"{dataset.dataset_id}_{dataset.coverage_id}_describe_coverage.xml"
    )


def list_coverage_ids(dataset: SourceDataset) -> List[str]:
    xml = get_capabilities(dataset)
    return re.findall(r"<wcs:CoverageId>([^<]+)</wcs:CoverageId>", xml)


def _cached_text_fetch(url: str, cache_path: Path) -> str:
    cache_path.parent.mkdir(parents=True, exist_ok=True)
    if cache_path.exists():
        return cache_path.read_text(encoding="utf-8")
    body = _http_get(url)
    text = body.decode("utf-8")
    cache_path.write_text(text, encoding="utf-8")
    return text


def fetch_coverage_geotiff(
    dataset: SourceDataset,
    min_lat: float,
    max_lat: float,
    min_lon: float,
    max_lon: float,
) -> Path:
    """Fetch (or reuse cached) a GeoTIFF subset of the coverage for the given
    WGS84 bounding box. Returns the path to the cached .tif file plus writes
    a .json sidecar recording the exact request for provenance.

    Verifies the coverage id actually exists (via DescribeCoverage /
    GetCapabilities discovery, not a guess) before fetching data.
    """
    available = list_coverage_ids(dataset)
    if dataset.coverage_id not in available:
        raise SourceFetchError(
            f"Configured coverageId '{dataset.coverage_id}' is not present in "
            f"WCS GetCapabilities from {dataset.wcs_base_url}. Available: {available}"
        )

    bbox_key = f"{min_lat:.6f}_{max_lat:.6f}_{min_lon:.6f}_{max_lon:.6f}"
    cache_key = f"{dataset.dataset_id}_{dataset.coverage_id}_{bbox_key}"
    digest = hashlib.sha256(cache_key.encode("utf-8")).hexdigest()[:16]
    tif_path = CACHE_DIR / f"{dataset.dataset_id}_{digest}.tif"
    meta_path = CACHE_DIR / f"{dataset.dataset_id}_{digest}.request.json"

    url = (
        f"{dataset.wcs_base_url}?service=WCS&version={dataset.wcs_version}"
        f"&request=GetCoverage&coverageId={dataset.coverage_id}"
        f"&subset=Lat({min_lat:.6f},{max_lat:.6f})"
        f"&subset=Long({min_lon:.6f},{max_lon:.6f})"
        f"&format=image/tiff"
    )

    if tif_path.exists() and meta_path.exists():
        return tif_path

    CACHE_DIR.mkdir(parents=True, exist_ok=True)
    body = _http_get(url, timeout=120)
    if body[:4] not in (b"II*\x00", b"MM\x00*"):
        raise SourceFetchError(
            f"GetCoverage response from {url} is not a TIFF (first bytes: {body[:200]!r}). "
            "Refusing to cache/use non-raster data."
        )
    tif_path.write_bytes(body)
    meta_path.write_text(
        json.dumps(
            {
                "url": url,
                "datasetId": dataset.dataset_id,
                "coverageId": dataset.coverage_id,
                "bbox_wgs84": {
                    "minLat": min_lat,
                    "maxLat": max_lat,
                    "minLon": min_lon,
                    "maxLon": max_lon,
                },
                "attributionText": dataset.attribution_text,
                "licence": dataset.licence,
                "usageRestrictions": dataset.usage_restrictions,
                "sha256": hashlib.sha256(body).hexdigest(),
                "byteLength": len(body),
            },
            indent=2,
        ),
        encoding="utf-8",
    )
    return tif_path
