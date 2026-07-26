# ADR-0002 — Geographic sources, projected CRS, and datums

**Status:** Accepted (provisional — see "Open" below)
**Date:** 2026-07-26
**Deciders:** Project owner (region choice, ADR-0000) / GIS pipeline implementation
**Relates to:** PLAN.md §4 (geographic tile format), §5 (terrain-modification
representation), §11 risk #2 ("GIS sources disagree on coastline,
projection, vertical datum, and accuracy"); ADR-0000 (region selection)

## Context

ADR-0000 fixed the region set (Lorient primary, Brest secondary, Brittany
coast). This ADR records the concrete, checkable decisions PLAN.md demands
before any tile ships: which source dataset, which projected CRS, which
vertical datum, which tide datum, and what is *not yet known* — because
PLAN.md is explicit that these must be recorded as metadata, never assumed.

The implementation is `Tools/GisPipeline/`. It is region-parameterised via
`Tools/GisPipeline/config/regions.json`; nothing below is hardcoded into the
pipeline code, only into that config file.

## Decision 1 — Source dataset: EMODnet Bathymetry DTM 2022 (WCS)

**Chosen:** `emodnet__mean_2022` coverage, served by the EMODnet Bathymetry
WCS at `https://ows.emodnet-bathymetry.eu/wcs` (WCS 2.0.1).

Discovery process actually followed (not guessed):

1. `GetCapabilities` on both the WMS and WCS endpoints, cached to
   `out/cache/EMODNET-DTM22_get_capabilities.xml`.
2. Enumerated `<wcs:CoverageId>` entries; found the versioned, dated
   coverage `emodnet__mean_2022` alongside a rolling `emodnet__mean` (not
   used — a rolling/continuously-updated coverage is not a locked input, so
   it cannot satisfy "the same locked inputs... produce equivalent decoded
   tile values").
3. `DescribeCoverage` on `emodnet__mean_2022` to confirm native grid
   (1/16 arc-minute ≈ 115 m), native CRS (EPSG:4326), and value semantics.
4. Fetched the full ISO 19115 metadata record via the CSW link embedded in
   `DescribeCoverage` (`sextant.ifremer.fr`) to get the documented vertical
   datum and licence — these are **not** present in the WCS capabilities
   response itself.

Why WCS and not WMS: WMS `GetMap` on this service returns a colour-mapped
*image* of the DTM (styled raster, for humans), not numeric elevation
values. WCS `GetCoverage` returns the actual float32 depth/elevation grid as
a GeoTIFF, which is what tile encoding needs.

Why EMODnet over GEBCO: EMODnet's native grid (~115 m) is roughly 4x finer
than GEBCO's 15 arc-second (~450 m) grid at this latitude, and EMODnet's WCS
returns numeric values directly. GEBCO's `wms.gebco.net` endpoint answered
`GetCapabilities` (WMS) but returned `HTTP 400` for a WCS `GetCapabilities`
request during this build, so it was not usable as a second numeric source
without further investigation. GEBCO remains a documented candidate
cross-check source, not yet integrated (see "Open").

**Value semantics (confirmed from the fetched data, not assumed):** the
coverage is one *signed* grid — positive values are land elevation above sea
level, negative values are water depth below sea level — which matches
PLAN.md §5's requirement that base elevation cover land and seabed in one
representation.

**Licence:** Creative Commons Attribution 4.0 International, per the ISO
metadata `MD_LegalConstraints/accessConstraints`. Explicit `otherConstraints`
restriction recorded verbatim: **"DO NOT USE FOR NAVIGATION"**. This is
fine for a game (fictionalised terrain), but it must never be presented to a
player as real-world-accurate navigational data, and it must not be repurposed
outside the game (e.g. exported as a chart). Recorded in
`config/regions.json` → `datasets.EMODNET-DTM22` and carried into every
tile's `attributionIds` header field.

**Attribution text used:**
> EMODnet Bathymetry Consortium (2022): EMODnet Digital Bathymetry (DTM 2022). https://sextant.ifremer.fr/record/ff3aff8a-cff1-44a3-a2c8-1910bf109f85

## Decision 2 — Target projected CRS: EPSG:2154 (RGF93 / Lambert-93)

**Chosen over EPSG:32630 (UTM zone 30N).**

Rationale:

- Both Lorient (−3.37°) and Brest (−4.52°) sit inside UTM zone 30N, so a
  zone-crossing problem does not itself force the choice.
- Lambert-93 is the French national legal reference CRS (IGN/SHOM), so if
  the pipeline later adds official French sources (`data.geopf.fr`, SHOM
  WMS — both reachable from this environment) they compose without a second
  reprojection step.
- Lambert-93 is a single conformal conic tuned for the shape of mainland
  France; local scale distortion across the whole country stays under
  ~0.1%, which is negligible next to the ~115 m native source resolution.
- It generalises to "add another French coastal region" (the ADR-0000
  requirement) better than a UTM zone choice would if a future region
  crossed 6°W or 0°.

Recorded explicitly per-tile in the binary header (`crsEpsg=2154`,
`horizontalDatum="RGF93"`) and in `config/regions.json` → `targetCrs`, with
this justification text duplicated into the config so the "why" travels with
the data, not just this document.

## Decision 3 — Vertical datum: recorded as split and partially unresolved (not assumed)

This is the direct answer to PLAN.md risk #2. The EMODnet DTM 2022 ISO
metadata states explicitly:

> "water depth (referring to the Lowest Astronomical Tide Datum - LAT)"

So: **water depth in this coverage is LAT-referenced.** That is recorded as
`verticalDatumWater = "LAT"` in both the dataset config and every tile
header.

**Land elevation vertical datum is not stated** in any metadata reachable
from this coverage. EMODnet's land elevation is known to be composited from
external topography sources whose individual vertical references are not
disclosed in the coverage/ISO metadata this pipeline could reach. Rather
than assume EGM2008, NGF-IGN69, or ellipsoidal height, this is recorded as:

```
verticalDatumLand = "UNSPECIFIED_SOURCE_MOSAIC"
```

with an explanatory note carried in both the config and every tile header.
**This is a known, load-bearing gap**, not an oversight: it must be closed
(by sourcing a land DEM with a documented vertical datum, e.g. IGN RGE ALTI,
or by accepting a stated worst-case error bound) before land elevation is
used for anything beyond the vertical-slice prototype's visual/gameplay
terrain. It does not block M1 because the slice does not yet make a
millimetre-accuracy engineering claim about land elevation, but it must be
tracked before any "historically accurate reconstruction" claim per
PLAN.md §12.

## Decision 4 — Tide datum: working assumption, explicitly unverified

Lorient and Brest tide/chart datum in French waters is normally SHOM's *Zéro
Hydrographique* (ZH), which is defined close to (though not always
identical to) Lowest Astronomical Tide. Since the EMODnet water depth layer
is LAT-referenced, this pipeline records:

```
tideDatum = "SHOM_ZH_ASSUMED_LAT_COMPATIBLE"
```

with a note in `config/regions.json` stating plainly that **this
compatibility has not been cross-validated against SHOM harmonic
constituents or tide-gauge data** — SHOM's WMS endpoint
(`services.data.shom.fr`) is reachable from this environment but tide
harmonics were out of scope for this build. This must be closed before
PLAN.md §6's tidal-window navigation model is allowed to treat `LAT` and
`tideWaterLevel` datum as interchangeable.

## Decision 5 — Accuracy/uncertainty: recorded per layer, not per tile

EMODnet's native grid (~115 m) is coarser than the 8 m tile spacing PLAN.md
§4 specifies. The pipeline **does not fabricate 8 m-resolution detail** — it
bilinearly resamples the ~115 m source onto the 8 m grid, which is
interpolation/smoothing, not new survey information. This is recorded as
`uncertaintyClass = 2` ("medium: native composite grid ~115 m, bilinearly
resampled to the 8 m tile grid. Not survey-grade at 8 m; suitable for a
vertical-slice prototype, not for navigation or engineering claims.") on
every layer directory entry in every tile, per PLAN.md §4's "per-layer
uncertainty/source metadata" requirement.

## Control-point sanity check

Per risk #2's falsification test ("import one 2×2 km tile; verify known
control points"), four points were sampled directly from the fetched
Lorient raster before tiling:

| Point | lat, lon | Sampled elevation | Expected sign |
|---|---|---|---|
| Keroman submarine base (land) | 47.7275, −3.3697 | +1.35 m | land (positive) ✓ |
| Lorient city quay (land) | 47.7480, −3.3660 | +6.62 m | land (positive) ✓ |
| Rade de Lorient mid-channel (water) | 47.7150, −3.3600 | −3.35 m | water (negative) ✓ |
| Larmor-Plage beachfront (near-shore) | 47.7050, −3.3600 | +0.27 m | borderline, expected given ~115 m source resolution |

All four are consistent with known geography and with the land/water sign
convention; the beachfront point being only marginally positive is exactly
what ~115 m source resolution predicts near a shoreline, not an error.

## Consequences

- `config/regions.json` is the single source of truth for CRS/datum/dataset
  facts; the binary tile header duplicates the resolved values (not the
  justification) so a tile is self-describing without the config file.
- Land elevation vertical datum and tide-datum compatibility are open,
  explicitly-flagged risks carried in both the config and this ADR — not
  silently assumed, per PLAN.md's explicit instruction.
- Adding a third region only requires a new entry in `config/regions.json`;
  no pipeline code changes.

## Open

- Source and integrate a documented-datum land DEM (e.g. IGN RGE ALTI) to
  replace `verticalDatumLand = "UNSPECIFIED_SOURCE_MOSAIC"`.
- Cross-validate `SHOM_ZH_ASSUMED_LAT_COMPATIBLE` against SHOM tide-gauge or
  harmonic data for Lorient and Brest.
- Investigate GEBCO WCS access (400 error on `wms.gebco.net` WCS
  `GetCapabilities` during this build) as a second numeric cross-check
  source, per risk #2's "sources disagree" concern.
- Decide whether EMODnet's "DO NOT USE FOR NAVIGATION" restriction requires
  additional in-game disclaimer text beyond the attribution already carried
  in tile headers.
