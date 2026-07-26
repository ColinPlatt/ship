# GisPipeline

Offline GIS preprocessing pipeline for the ship project. Converts live
bathymetry/elevation coverage from EMODnet Bathymetry into the versioned
binary tile format specified in `PLAN.md` §4/§5. Pure Python: numpy + pyproj
+ Pillow + stdlib only (no GDAL/rasterio).

Region-parameterised: Lorient (primary) and Brest (secondary) are both
entries in `config/regions.json`, not hardcoded paths. Adding a third region
is a config change, not a code change.

See `Docs/Decisions/ADR-0000-region-selection.md` (why these regions) and
`Docs/Decisions/ADR-0002-geographic-sources-and-datums.md` (why this
dataset, this CRS, and the datum caveats — read this before trusting land
elevation or tide compatibility for anything beyond the prototype).

## Environment

This pipeline was built and run against the pinned interpreter at
`/tmp/claude-1001/venv2/bin/python` (Python 3.10.12; numpy 2.2.6, pyproj
3.7.1, Pillow 12.3.0). No `requests` package is present — the fetcher uses
`urllib.request` from the standard library instead. No TOML parser is
present either (no `tomllib`/`tomli`/`toml`), so region config is JSON, not
TOML.

Network: only a fixed host allowlist is reachable from the build sandbox.
The fetcher talks to `ows.emodnet-bathymetry.eu` (WCS) and, for licence/
vertical-datum metadata only, `sextant.ifremer.fr` (the CSW endpoint linked
from the WCS `DescribeCoverage` response). If you run this from a different
network, both must be reachable, or the pipeline must run purely from an
already-warm `out/cache/`.

## Running it

From `Tools/GisPipeline/`:

```bash
# Fetch + encode one region (hits the network on first run; cached after)
/tmp/claude-1001/venv2/bin/python -m gis_pipeline.encode --region lorient
/tmp/claude-1001/venv2/bin/python -m gis_pipeline.encode --region brest
# or both:
/tmp/claude-1001/venv2/bin/python -m gis_pipeline.encode --all

# Decode + validate: hash-verifies every tile and checks that every shared
# tile edge is byte-identical between neighbours
/tmp/claude-1001/venv2/bin/python -m gis_pipeline.decode --region lorient
/tmp/claude-1001/venv2/bin/python -m gis_pipeline.decode --region brest

# Inspect a single tile's header/layers
/tmp/claude-1001/venv2/bin/python -m gis_pipeline.decode --tile out/tiles/lorient/0/tile_0_0.bin

# Reproducibility + edge-equality + round-trip test suite (stdlib unittest,
# no pytest in the venv)
/tmp/claude-1001/venv2/bin/python -m unittest discover -s tests -v
```

Outputs go to `Tools/GisPipeline/out/` (gitignored by the repo's existing
`Tools/GisPipeline/out/` rule):

```
out/cache/                          raw WCS responses (GeoTIFF + capabilities
                                     XML), keyed by request bbox hash, plus a
                                     .request.json sidecar recording the exact
                                     URL, licence text, and sha256 of each fetch
out/tiles/<region>/<lod>/tile_x_y.bin   binary tiles
out/tiles/<region>/<lod>/manifest.json  region manifest (hashes, bounds,
                                         source versions, attribution)
```

Because every network response is cached to disk before anything derives
from it, re-running `encode.py` against a warm cache does **not** touch the
network again — verified during this build by monkeypatching the HTTP layer
to raise on any call and re-running the full Lorient encode from cache only;
it produced byte-identical tiles to the original live run.

## Source dataset

**EMODnet Bathymetry Digital Terrain Model, 2022 release** (`emodnet__mean_2022`),
fetched via WCS 2.0.1 from `https://ows.emodnet-bathymetry.eu/wcs`.

- Native grid: 1/16 arc-minute (≈115 m at this latitude), EPSG:4326.
- Values: one *signed* elevation grid — positive = land elevation above sea
  level, negative = water depth below sea level.
- **Licence: Creative Commons Attribution 4.0 International.**
- **Explicit source restriction: "DO NOT USE FOR NAVIGATION."**
- Attribution (also carried in every tile's `attributionIds` header field
  and in each region's `manifest.json`):

  > EMODnet Bathymetry Consortium (2022): EMODnet Digital Bathymetry (DTM 2022). https://sextant.ifremer.fr/record/ff3aff8a-cff1-44a3-a2c8-1910bf109f85

- Coverage/layer identity was **discovered, not guessed**: `GetCapabilities`
  was issued against both the WMS and WCS endpoints, coverage IDs were
  enumerated, and `emodnet__mean_2022` (a dated, versioned coverage) was
  selected over the rolling `emodnet__mean` because a continuously-updated
  coverage cannot be a "locked input" for reproducibility purposes.
- Vertical datum: water depth is documented as LAT-referenced (Lowest
  Astronomical Tide); land elevation vertical datum is **not documented** by
  the source and is recorded as `UNSPECIFIED_SOURCE_MOSAIC` rather than
  assumed. See ADR-0002 for the full reasoning and what needs to happen
  before this gap can close.

GEBCO (`wms.gebco.net`) was investigated as a second/cross-check source; its
WMS `GetCapabilities` answered but its WCS `GetCapabilities` returned
`HTTP 400` during this build, so it is documented in ADR-0002 as a follow-up,
not integrated here.

No synthetic/fabricated terrain is used anywhere in this pipeline. Every
number in every shipped tile traces back to a cached, hash-recorded response
from the live EMODnet WCS.

## CRS / datum decisions (short version — see ADR-0002 for the "why")

| Field | Value |
|---|---|
| Horizontal CRS | EPSG:2154 (RGF93 / Lambert-93) |
| Horizontal datum | RGF93 |
| Vertical datum (water) | LAT (Lowest Astronomical Tide) — documented by source |
| Vertical datum (land) | `UNSPECIFIED_SOURCE_MOSAIC` — **not** documented by source, tracked as an open risk |
| Tide datum | `SHOM_ZH_ASSUMED_LAT_COMPATIBLE` — working assumption, **not yet cross-validated** |
| Source horizontal accuracy | ~115 m native grid, bilinearly resampled to 8 m tiles (`uncertaintyClass=2` on every layer) |

## Generated tile format

**Schema version 1** (`SCHEMA_VERSION` in `gis_pipeline/tile_format.py`,
magic bytes `SGTL`). Implements PLAN.md §4:

- 256×256 authoritative cells, 8 m spacing, one shared apron cell per edge
  (258×258 stored per tile).
- Tile address `(datasetVersion, regionId, lod, x, y)`.
- Header carries: magic + schema version, dataset/region IDs, tile ID + LOD,
  CRS/region anchor, bounds/dims/spacing, horizontal + vertical (water and
  land, separately) + tide datum identifiers, a layer directory (with
  per-layer type, dtype, shape, uncertainty class, and source dataset id),
  a SHA-256 content hash, and attribution IDs.
- Elevation is signed int16 **centimetres**, one representation for both
  land and seabed (positive above sea level, negative below), per PLAN.md
  §5.
- A derived water/land mask layer (uint8, 0=land/1=water) is included,
  computed deterministically from the elevation sign.

**Currently populated layers:** elevation (`LAYER_TYPE_ELEVATION_CM`) and
water mask (`LAYER_TYPE_WATER_MASK`). PLAN.md §4 also lists seabed material,
river/channel vectors, navigation hazards, settlement/industry anchors, and
climate/biome identifiers as tile layers; those are **not implemented in
this version** — there was no real source data fetched for them in this
build, and per the task's explicit instruction, this pipeline does not
fabricate placeholder content for a layer type it lists in the format. The
layer directory is open-ended (layer type codes 3+ are reserved) so adding
them later is additive, not a format break.

Row/column convention (must match between encoder and any consumer): row 0
is the southmost row (minimum Y in the target CRS), row index increases
northward; column 0 is the westmost column, column index increases eastward.

### Reproducibility and shared-edge guarantees

Both are enforced by construction, not just tested after the fact: every
sample point's world coordinate is computed directly from the tile's own
core origin (`tiling.py:tile_sample_grid_m`), never accumulated tile-to-tile,
so two tiles that share an edge compute that edge's world coordinates
identically, and identical world coordinates through a deterministic
bilinear sampler + deterministic rounding always produce identical
centimetre values.

`tests/test_pipeline.py` (stdlib `unittest`, run via
`python -m unittest discover -s tests -v`) checks this against real,
already-fetched data:

- `TestSingleTileReproducibility` — building the same tile twice from the
  same cached source raster produces byte-identical encoded output.
- `TestFullRegionReproducibility` — running the full region pipeline twice
  into separate output directories produces byte-identical tile files (and
  identical manifests once the run-specific output path field is excluded).
- `TestDecodeEncodeRoundTrip` — `decode(encode(tile))` re-encodes to the
  exact original bytes; a single flipped byte anywhere in a tile is rejected
  by the content-hash check.
- `TestSharedEdgeEquality` — for every pair of adjacent tiles in the real
  Lorient (4×4) and Brest (2×2) tile grids, the apron-vs-core samples on
  every shared edge are compared with `numpy.array_equal` for **every**
  layer; all comparisons passed exactly (0 mismatches) against the live
  EMODnet fetch performed during this build.

## Known limitations / follow-ups

- Only elevation + a derived water mask are populated; the remaining
  PLAN.md §4 layer types need their own real sources (see above).
- Land elevation vertical datum and tide-datum compatibility are open risks,
  tracked in ADR-0002, not resolved here.
- Source horizontal resolution (~115 m) is coarser than the 8 m tile grid;
  values are interpolated, not surveyed, at 8 m. This is recorded per-layer
  as `uncertaintyClass=2`, not hidden.
- 4 m LOD tiles (PLAN.md §4's "optional... only for a proven
  construction-focus need") are not implemented; `lod` is a first-class
  header/config field so adding them is additive.
