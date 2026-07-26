# ADR-0000 — Vertical-slice region selection

**Status:** Accepted (provisional — see "Open" below)
**Date:** 2026-07-26
**Deciders:** Project owner
**Relates to:** PLAN.md §10 (M0), §13 (Harbour Pass), "Decisions required during M0"

## Context

PLAN.md lists "exact coastal region, source datasets, licences, CRS, and
vertical/tide datums" as an M0 blocker. Region choice is load-bearing because it
determines the tile set, the projected CRS, the tide datum, and whether the
slice's core mechanics — tidal windows and maintenance dredging — have any
natural justification.

The candidate set was constrained by what the offline GIS pipeline can actually
reach: EMODnet Bathymetry, GEBCO, SHOM, and the IGN geoplatform all have strong
coverage of the French coast.

## Decision

Use the **Brittany coast, France**, with two configured regions:

- **Lorient — primary detailed region.** Blavet/Scorff estuary and the Rade de
  Lorient, anchor ≈ 47.72 N, −3.37 W.
- **Brest — secondary configured region.** Rade de Brest and le Goulet,
  anchor ≈ 48.36 N, −4.52 W.

Lorient carries the M2 "Harbour Pass" 2 × 2 km test area.

## Rationale

Lorient is primary because it exercises the mechanics PLAN.md treats as core:

- Meaningful tidal range (≈ 5 m), so tidal windows constrain real decisions
  rather than being decorative.
- An estuarine, silting approach, which gives maintenance dredging a genuine
  reason to exist and makes the prototype beat "the steamer cannot safely reach
  the proposed berth" arise from real bathymetry rather than authored gating.
- A real 1895-era working port with shipbuilding heritage, consistent with the
  era decision in PLAN.md §12.

Brest is retained as a second region because its deep natural roadstead and
large breakwaters exercise a different infrastructure profile. It is a
configuration entry, not a fork: the pipeline is region-parameterised so adding
or switching regions is a config change.

## Consequences

- The GIS pipeline must be region-parameterised from the start. No hardcoded
  region paths.
- Projected CRS and vertical/tide datum must be explicit per-region metadata.
  The specific CRS choice (EPSG:2154 Lambert-93 vs EPSG:32630 UTM 30N) is
  recorded in ADR-0002, not here.
- Source licence and attribution obligations for EMODnet/GEBCO/SHOM must be
  tracked per dataset and carried in tile metadata, per PLAN.md §4.

## Open

Not yet decided, and required before this ADR moves from provisional to firm:

- The exact 2 × 2 km Harbour Pass bounds within the Rade de Lorient.
- Whether the scenario makes a historical-reconstruction claim for 1895 Lorient
  or is labelled historically inspired. PLAN.md §12 requires evidence before the
  former. Default remains **historically inspired**.
- Confirmation that source licences permit redistribution of derived tiles in a
  shipped game, not merely development use.
