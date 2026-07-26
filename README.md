# Global Shipping & Seaport Tycoon

Planning documents:

- [`prompt.md`](prompt.md) — product vision and build brief
- [`PLAN.md`](PLAN.md) — scoped architecture, prototype, milestones, budgets, risks, feature classification, and decision gates
- [`Docs/Decisions/`](Docs/Decisions/) — architecture decision records

## Status

Milestone **M0 — Scope and foundation** is in progress. Unity 6.3
(`6000.3.0f1`) is pinned in `ProjectSettings/ProjectVersion.txt`.

### In place

- **Simulation core** — [`Assets/Game/Core/`](Assets/Game/Core/). Pure C#
  with no `UnityEngine` references and no external packages, so it builds
  and tests outside the editor. Covers typed domain units with checked
  integer arithmetic, a deterministic clock and seeded RNG streams, the
  command pipeline, sparse terrain deltas, and versioned save/load with
  migrations. 69 tests pass via
  [`Tools/CoreTests/build-and-test.sh`](Tools/CoreTests/build-and-test.sh),
  including the fixed-clock determinism and save round-trip checks that M0
  requires.
- **GIS pipeline** — [`Tools/GisPipeline/`](Tools/GisPipeline/).
  Reproducible EMODnet bathymetry fetch and tile encoder for Lorient and
  Brest, pinned to a dated coverage and verified to reproduce byte-identical
  tiles from cache.
- **Unity scaffolding** — folder tree and assembly definitions under
  `Assets/Game/`. Structure only; the `Ship.Unity.*` assemblies contain no
  implementation code yet.

### Outstanding for M0

- CI builds.
- Empty Android and Linux player builds. The Unity project has been
  scaffolded by hand and not yet opened in the editor.
- Region source and licence audit sign-off (drafted in
  [`ADR-0002`](Docs/Decisions/ADR-0002-geographic-sources-and-datums.md),
  which records the unresolved land vertical datum).
