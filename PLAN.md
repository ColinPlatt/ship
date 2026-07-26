# Global Shipping & Seaport Tycoon — Vertical-Slice Plan

**Plan date:** 2026-07-26  
**Source brief:** `prompt.md` version 0.1  
**Project state:** Blank slate. The repository has no Unity project, packages, code, assets, tests, or CI yet.

## Executive recommendation

Build this as three successively larger products:

1. A small technical nucleus that proves editable real-world terrain, tide-aware navigation, one port call, and portable saves.
2. A playable scenario that proves the complete dredge → build → berth → handle cargo → earn → expand loop.
3. The polished 10–15 km vertical slice described in the brief.

Do not treat the entire section 37 feature list as the first milestone. It combines several independent R&D projects and is closer to an alpha program than a conventional vertical slice.

Planning assumptions:

- One offline, single-player region.
- A fixed **1895** technology snapshot.
- “Integrated Tycoon Lite”: the player controls one port, a small fleet, and one simplified shipyard; the outside world is abstracted.
- A 10–15 km regional view with only a 3–5 km harbour core resident at the highest authoritative detail.
- Automated harbour manoeuvring with player planning and infrastructure decisions, not manual ship piloting.
- A contract-led slice economy, not a simulated global economy.
- Android is exercised from the first runnable build, not ported at the end.

---

## 1. Recommended Unity packages

Create the project from the Unity 6.3 LTS Universal 3D template. Use the latest production patch of 6000.3 that passes the project smoke tests, then pin both the Editor version and package lockfiles. Unity currently supports 6.3 LTS through December 2027, so the project also needs a deliberate engine-upgrade review before that date.

### Install at project creation

| Package | Package ID | Purpose |
|---|---|---|
| Universal Render Pipeline | `com.unity.render-pipelines.universal` | Shared mobile/desktop renderer and quality profiles |
| Input System | `com.unity.inputsystem` | Touch, mouse, keyboard, rebinding, and device-independent actions |
| Addressables | `com.unity.addressables` | Asynchronous geographic and visual-content streaming |
| Burst | `com.unity.burst` | Profiled terrain, navigation, and batch simulation work |
| Collections | `com.unity.collections` | Job-safe containers for bounded hot paths |
| Mathematics | `com.unity.mathematics` | Data-oriented numeric types and math |
| Test Framework | `com.unity.test-framework` | Edit-mode and play-mode tests |
| Performance Testing | `com.unity.test-framework.performance` | Repeatable timing and allocation gates |
| Memory Profiler | `com.unity.memoryprofiler` | Android and desktop memory budgets |
| Profile Analyzer | `com.unity.performance.profile` | Frame comparison and regression analysis |
| Android Logcat | `com.unity.mobile.android-logcat` | On-device diagnostics |

UI Toolkit is engine-integrated. Start with it for editor tools, menus, and management panels. Validate touch latency, text entry, safe areas, and large scrolling lists on the Android reference devices before committing every runtime screen to it.

### Add only after a short validation spike

- Splines for authored quay, breakwater, road, and rail curves. The authoritative structure geometry must remain project-owned data.
- Cinemachine for camera polish if it does not complicate the global-to-close camera transitions.
- Adaptive Performance only after selecting supported Android providers and proving useful thermal behaviour.
- Localization when the vertical-slice interface vocabulary has stabilised.

### Explicitly defer

- Entities/DOTS as a project-wide architecture.
- AI Navigation/NavMesh as maritime authority.
- Netcode, cloud saves, runtime GIS readers, and public mod tooling.
- Third-party water, persistence, or GIS frameworks until a source, licence, platform, and maintenance audit is complete.

Commit `ProjectVersion.txt`, `Packages/manifest.json`, and `Packages/packages-lock.json`. Package upgrades happen on a dedicated branch with Android and Ubuntu smoke tests.

---

## 2. Assembly and namespace structure

Use a small number of architectural assemblies. Do not create an assembly per feature.

| Assembly / namespace | Responsibility | Unity references |
|---|---|---|
| `Ship.Domain` | Stable IDs, units, immutable definitions, authoritative state, commands, validation results | None |
| `Ship.Geography` | Tile schema/decoding, coordinates, elevation queries, terrain deltas, dirty-region tracking | None |
| `Ship.Navigation` | Clearance, routing, tide windows, berth paths, reservations, kinematic validation | None |
| `Ship.Simulation` | Fixed clock, command processing, economy, construction, cargo, ships, shipyards, weather | None |
| `Ship.Persistence` | Save DTOs, binary codecs, checksums, migrations, corruption validation | None |
| `Ship.Unity.Content` | ScriptableObject authoring and conversion to immutable runtime definitions | Yes |
| `Ship.Unity.Presentation` | Terrain/water meshes, ship proxies, animation, pooling, overlays, effects | Yes |
| `Ship.Unity.UI` | UI Toolkit views, input-to-command adapters, read models | Yes |
| `Ship.Unity.Platform` | Android/Linux filesystem, lifecycle, quality, and device adapters | Yes |
| `Ship.Unity.Runtime` | Composition root and scene bootstrap; wires pure systems to Unity adapters | Yes |
| `Ship.Editor.Gis` | Editor-only tile inspection, import validation, attribution tools | Editor only |
| `Ship.Tests.EditMode` | Domain, geography, navigation, simulation, persistence, and deterministic tests | Test only |
| `Ship.Tests.PlayMode` | Presentation, input, scene, streaming, save, and platform smoke tests | Test only |

Dependency direction:

```text
Ship.Domain
├── Ship.Geography
├── Ship.Navigation       (Domain + Geography)
├── Ship.Simulation       (Domain + Geography + Navigation)
└── Ship.Persistence      (pure-state assemblies only)

Ship.Unity.* adapters depend inward on the pure assemblies.
Ship.Unity.Runtime is the only composition root.
Pure assemblies never reference UnityEngine, MonoBehaviour, scenes, or ScriptableObjects.
```

Place the external preprocessing tool under `Tools/GisPipeline/`, with its own dependency lock, tests, source manifests, and generated-format version.

---

## 3. Core simulation data model

### Authoritative aggregate

`WorldState` owns:

- `CampaignState`
- `SimClock`
- `RegionState`
- `TerrainDeltaStore`
- `PortState`
- `VesselStore`
- `BerthStore`
- `ConstructionProjectStore`
- `InventoryStore`
- `CargoContractStore`
- `RouteStore`
- `ShipyardState`
- `EconomyState`
- `WeatherState`

State holds stable typed IDs and immutable content IDs. It never stores a GameObject, Component, ScriptableObject, scene reference, animation state, or platform path.

### Definitions and instances

- ScriptableObjects are authoring assets only.
- At startup they are converted into an immutable `DefinitionCatalog`.
- Saveable instances reference definitions with stable IDs and a content-version hash.
- Missing or incompatible definitions fail validation before a save is loaded.

### Commands, systems, and events

```text
Input/UI
  → immutable command
  → validation and preview
  → application on a fixed tick
  → authoritative state change
  → result/domain events
  → presentation and UI read models
```

All player mutations use commands. Examples include `PreviewDredging`, `CommitEarthworks`, `PlaceQuay`, `AcceptContract`, `OrderVessel`, and `QueueShipBuild`.

### Time and determinism

- Use one integer simulation clock and schedule systems from it.
- Initial cadences: local manoeuvring at 5 Hz, operational work at one simulated minute, strategic/economic work at one simulated day.
- Pause and speed controls advance scheduled ticks; render frame rate never changes results.
- Money, time, mass, volume, inventory, elevation, and design limits use explicit integer units.
- Random systems use named seeded streams and stable iteration order.
- Cross-platform tests require the same decisions, event order, inventories, cash, and quantized spatial state. Visual floating-point output need not be bit-identical.
- Jobs/Burst calculate bounded work from immutable snapshots and publish results only at tick boundaries.

### Vessel state

A vessel is always in exactly one location mode:

- Abstract off-map transit
- Regional route
- Local kinematic pose
- Berth
- Anchorage/queue
- Shipyard

Only local vessels receive visual GameObjects.

---

## 4. Geographic tile format

Raw GeoTIFF, NetCDF, shapefiles, and source databases remain in the offline GIS pipeline. Runtime receives immutable, versioned, Unity-ready tiles.

### Coordinate policy

- WGS84 identifies regions globally.
- Each detailed region uses a documented metric projected CRS or local ENU frame.
- The geographic layer uses double precision where needed; Unity visuals use local floats and a floating origin.
- Horizontal CRS, vertical datum, tide datum, source accuracy, and transformations are explicit metadata, never assumptions.

### Slice tile profile

- 256 × 256 authoritative cells.
- 8 m spacing for the normal editable core.
- Optional 4 m tiles only for a proven construction-focus need.
- One shared/apron cell around each tile for seam-safe derived data.
- Tile address: `(datasetVersion, regionId, lod, x, y)`.
- A 2 × 2 km technical prototype fits approximately one 8 m tile; the later region streams several tiles.

### Binary layout

Header:

- Magic and schema version
- Dataset and region IDs
- Tile ID and LOD
- CRS/region anchor
- Bounds, dimensions, and cell spacing
- Horizontal and vertical datum identifiers
- Layer directory
- Content hash
- Attribution/licence IDs

Layers:

- Quantized signed base elevation for both land and seabed
- Source water/coast mask
- Seabed material
- River/channel vectors
- Navigation hazards and restrictions
- Settlement/industry anchors
- Climate/biome identifiers
- Per-layer uncertainty/source metadata

Decode authoritative elevation to signed integer centimetres. Shared-edge ownership and quantization must produce identical edge samples.

Each tile is an Addressable byte asset. Let Addressables/AssetBundle LZ4 compression handle runtime packaging initially rather than inventing another compression dependency. A region manifest indexes hashes, source versions, bounds, resolutions, and required attribution.

The pipeline must be reproducible: the same locked inputs and tool versions produce equivalent decoded tile values and metadata.

---

## 5. Terrain-modification representation

Authoritative elevation is:

```text
currentElevation =
    baseElevation
  + scenarioDelta
  + earthworksDelta
  + sedimentDelta
```

- Base elevation is immutable.
- Delta layers are per-tile sparse 16 × 16 blocks in integer centimetres.
- A changed tile owns a monotonically increasing revision.
- Save files contain changed blocks, not replacement source terrain.

### Edit transaction

1. Sample the brush or target profile.
2. Produce a deterministic preview.
3. Calculate cut/fill volume, material, disposal/reuse, cost, duration, slopes, and affected structures.
4. Display invalidity and warnings.
5. On acceptance, create a construction project.
6. Apply committed delta patches as construction progresses.
7. Publish new derived data at a tick boundary.

Keep bounded before/after patches for undo/redo. Save the resulting terrain state, not an unlimited edit history.

### Dirty-data graph

An edit invalidates only intersecting tiles and seam neighbours:

```text
Elevation revision
├── render mesh and normals
├── shoreline and water mask
├── collider/picking surface
├── depth and engineering overlays
├── placement/foundation validity
├── navigation clearance/connectivity
└── sediment and exposure fields
```

Worker jobs read immutable tile snapshots. Completed revisions are atomically published; stale work is discarded. Quays, roads, rails, and breakwaters remain vector/structure entities even when they generate terrain patches.

---

## 6. Maritime navigation approach

Use four levels:

1. An abstract global port/route graph.
2. A small regional maritime graph.
3. A clearance-aware local water grid.
4. Curated final-approach, turning, and berthing manoeuvres.

Only levels 3 and 4 need depth in the vertical slice. The outside world can be off-map endpoints.

Each vessel derives a `NavigationProfile` containing:

- Draught
- Beam and length
- Required under-keel clearance
- Squat allowance
- Minimum channel width
- Turning radius
- Speed/turn limits
- Weather and tide restrictions
- Tug requirement

```text
availableDepth = tideWaterLevel - currentBedElevation
safeDepth       = draught + underKeelClearance + squatAllowance
```

A cell or edge is valid only when depth, lateral clearance, curvature, structures, restrictions, reservations, and current weather pass.

Implementation sequence:

- Build clearance bands and connected sectors from local terrain.
- Use hierarchical A* or Theta* to find a corridor.
- Smooth the corridor and validate it against vessel kinematics.
- Use heading-state Hybrid A* only for constrained final approaches that fail ordinary smoothing.
- Use authored/derived berth manoeuvre primitives for the first slice.
- Follow paths with deterministic fixed-tick kinematics; Unity physics is presentation-only.
- Reserve channels and berths to prevent traffic deadlocks.
- Cache by vessel profile, tide band, terrain revision, and restriction revision.
- Terrain edits invalidate only intersecting navigation sectors.

The first tide model uses discrete tidal windows. Continuous tide prediction and current-assisted routing can follow after the basic constraints are correct.

---

## 7. Save architecture

Use a portable `.ship` ZIP container with explicitly versioned entries:

```text
manifest.json
campaign.bin
world.bin
terrain/<tile-id>.delta
blueprints.bin
thumbnail.png              optional
```

`manifest.json` records:

- Save/schema and game build versions
- Campaign and region IDs
- Base geography dataset version
- Definition-catalog hashes
- Required mods, when supported
- Entry sizes and SHA-256 checksums
- Creation/update timestamps and playtime

Rules:

- Use explicit DTO codecs; never serialize scene objects as authoritative state.
- Capture snapshots only at a simulation tick boundary.
- Copy a bounded snapshot, then compress and write off the main thread.
- Write a temporary sibling, flush, validate it, then rename/replace through the platform adapter.
- Retain rotating backups.
- Load into DTOs, validate all IDs/hashes/ranges, migrate, then construct live state.
- Migrations are ordered `N → N+1` steps with fixture saves in tests.
- Campaign data and geographic deltas are shared logically between Android and Linux.
- Player settings, key bindings, device quality, and filesystem paths live outside the shared save.
- Cloud sync later transfers the same container and adds conflict metadata; it does not change simulation serialization.

---

## 8. Android performance budget

These are provisional acceptance gates to validate, not claims about unbuilt code.

Reference floor:

- Snapdragon 778G / Adreno 642L-class device and a comparable Mali-G68 device
- 6 GB RAM
- Android 11 or newer as the provisional product floor
- ARM64 IL2CPP release build
- Vulkan first, with an OpenGL ES 3 fallback decision made during M0
- Landscape, 1440 × 810 internal 3D resolution with dynamic scaling

| Area | Gate |
|---|---|
| Frame | Sustained 30 FPS; p95 ≤ 30 ms and p99 ≤ 33.3 ms after a 30-minute stress run |
| CPU/GPU | Main thread p95 ≤ 12 ms; simulation jobs ≤ 8 ms wall time; GPU p95 ≤ 25 ms |
| Hitches | Frames over 50 ms fewer than one per minute during normal play |
| Allocation | 0 B/frame steady state; average under 5 KB/s outside transitions |
| Rendering | ≤ 400 batches, ≤ 150 SetPass calls, ≤ 1.5 M visible triangles |
| Runtime objects | ≤ 3,500 active GameObjects and ≤ 300 per-frame behaviours |
| Vessels/cargo | ≤ 64 visible vessels, 16 at highest LOD; ≤ 256 instanced cargo visuals and 64 local cargo agents |
| Memory | Normal process footprint ≤ 1.6 GB; transient peak ≤ 1.8 GB |
| Resident data | Textures ≤ 450 MB; terrain/derived grids ≤ 256 MB; simulation/navigation ≤ 180 MB |
| Terrain | 8 m authoritative grid; approximately 4 × 4 km maximum highest-detail resident working set |
| Simulation | Slice cap of 100k strategic, 10k operational, and 1k local high-fidelity records |
| Edit feedback | Brush preview and clearance feedback ≤ 100 ms p95 |
| Navigation | Local query ≤ 5 ms p95 on a worker; affected-sector rebuild ≤ 150 ms; publish ≤ 2 ms |
| Save | Slice save ≤ 32 MB; autosave ≤ 5 s; main-thread pause ≤ 8 ms |
| Loading | Cold start ≤ 12 s; cached active-region load ≤ 5 s |
| Install/data | Base download target ≤ 350 MB; first region pack ≤ 650 MB; installed footprint ≤ 1.5 GB |

When the simulation cannot keep up at high time acceleration, slow simulated time and tell the player. Never accumulate an unbounded tick backlog.

---

## 9. Ubuntu performance budget

Reference target:

- Ubuntu 24.04 LTS
- Ryzen 5 3600 / Core i5-10400-class six-core CPU
- 16 GB RAM and SSD
- GTX 1660 6 GB / RX 5600 XT-class GPU
- Vulkan, 1920 × 1080, Desktop High profile

| Area | Gate |
|---|---|
| Frame | Sustained 60 FPS; p95 ≤ 15.5 ms and p99 ≤ 16.7 ms |
| CPU/GPU | Main thread p95 ≤ 6.5 ms; simulation jobs ≤ 5 ms; GPU p95 ≤ 13 ms |
| Allocation | 0 B/frame steady state |
| Rendering | ≤ 1,500 batches, ≤ 450 SetPass calls, ≤ 6 M visible triangles |
| Runtime objects | ≤ 15,000 active GameObjects and ≤ 1,000 per-frame behaviours |
| Vessels/cargo | ≤ 256 visible vessels, 64 at highest LOD; ≤ 2,000 instanced cargo visuals and 256 local agents |
| Memory | Process footprint ≤ 5 GB normal / 6 GB transient; VRAM ≤ 4.5 GB |
| Resident data | Textures ≤ 2 GB; terrain/derived data ≤ 1 GB; simulation/navigation ≤ 512 MB |
| Simulation | The same slice entity cap and authoritative results as Android |
| Navigation | Local query ≤ 2 ms p95; affected-sector rebuild ≤ 50 ms; publish ≤ 1 ms |
| Save | Same ≤ 32 MB logical save; autosave ≤ 2 s; main-thread pause ≤ 4 ms |
| Loading | Cold start ≤ 10 s; cached region transition ≤ 3 s |
| Install/data | Compressed install ≤ 4 GB; installed footprint ≤ 8 GB; configurable region cache |

Desktop may use denser presentation meshes, textures, effects, traffic visuals, and update rates. It must not use a different authoritative terrain/nav resolution for the shared slice; that would violate identical simulation outcomes across quality profiles.

---

## 10. Vertical-slice milestones

| Milestone | Deliverable | Exit criteria |
|---|---|---|
| **M0 — Scope and foundation** | Pin Unity/packages; select region, exact datasets/licences/datums, reference hardware, art references, and slice contract; create assemblies, tests, CI builds, fixed-clock runner, and save-schema skeleton | Empty Android and Linux builds launch; fixed-clock and save round-trip tests pass; region source/licence audit is approved; budgets and cut list are recorded |
| **M1 — Geographic viewer** | Reproducible GIS pipeline, versioned tiles, terrain/water presentation, camera, touch/mouse navigation, survey/bathymetry overlays | Rebuilding locked inputs gives equivalent decoded data; datum/control-point checks pass within declared source accuracy; target region streams within memory budgets |
| **M2 — Technical nucleus: Harbour Pass** | Thin end-to-end loop with one real 2 × 2 km area, one ship, one dredge/reclaim tool, one quay/warehouse, one contract, one port call, payment, save/load | All prototype criteria in section 13 pass; this is the first continue/cut investment gate |
| **M3 — Terrain engineering and construction** | Robust tiled edits, spoil accounting, project cost/time/progress, segmented quay, breakwater, simple rail, undo/redo, incremental derived data | Analytic volume tests pass within tolerance; only dirty sectors rebuild; 50 mixed edits undo/redo and save/load; invalid slopes/foundations explain failure |
| **M4 — Navigation and port operations** | Tide/depth/width/turn checks, approach/turn/berth/depart states, queues/reservations, three mechanically distinct ship archetypes | Ships pass/fail controlled channels for the correct reason; a marginal route uses a tidal window; 100 repeated calls complete without deadlock and independently of render FPS |
| **M5 — Cargo, terminal, and economy** | Four cargoes across at most two handling chains, off-map industries/settlement, contracts, storage, crane/rail throughput, costs, revenue, congestion | Cargo/cash conservation tests pass; changing the actual bottleneck changes throughput; a 60–90 minute scenario offers at least two viable investment choices |
| **M6 — Shipyard and light customisation** | One yard, build queue, template ship configuration, yard constraints, two dredger choices, limited crane and warehouse presets | A standard design is built and enters service; at least three changes create visible trade-offs; invalid designs name the violated constraint; all configuration round-trips through saves |
| **M7 — Environment, presentation, and UX** | Simple tide/weather/siltation, scalable water/wakes, construction/cargo animation, sound, three quality profiles, production touch and desktop UI | Complete scenario works touch-only and mouse-only; quality profiles produce the same state; fixed-camera visual reviews and reference-device performance captures pass |
| **M8 — Content and hardening** | Full regional dressing, tutorial, balance, 5–8 content ship entries built from three mechanics, save migration/backups/corruption handling, accessibility, instrumentation | First-time testers finish without coaching; two-hour soak and repeated save/load pass; no blocker/critical bugs; performance and licence/attribution audits pass |

No milestone starts content scaling until the previous milestone’s correctness, usability, memory, and frame-time gates pass.

---

## 11. Ten highest technical risks

| Rank | Risk | Earliest mitigation and falsification test |
|---|---|---|
| 1 | The requested slice is too large | Make M2 a stop/go nucleus; defer blank-sheet design, global economy, politics, global streaming, and broad configurators |
| 2 | GIS sources disagree on coastline, projection, vertical datum, and accuracy | Lock one source stack in M0; import one 2 × 2 km tile; verify known control points and preserve uncertainty/provenance |
| 3 | One terrain edit fans out into stale or racing render, shoreline, placement, nav, overlay, and save data | Use tile revisions, immutable worker snapshots, atomic publication, and randomized edit/path/save stress tests |
| 4 | A depth-valid path can still be too narrow or impossible to turn/berth | Test every archetype against controlled channels at three tide states before traffic or content expansion |
| 5 | Android thermal limits and Adreno/Mali shader divergence defeat the visual target | Run a 30-minute worst-case benchmark on both reference GPUs from M1 onward; scale water/reflections/traffic independently |
| 6 | Cross-platform determinism conflicts with floating point, Jobs/Burst, and migrations | Use integer authoritative quantities, explicit RNG, stable IDs/order, canonical state hashes, and interrupted-save tests |
| 7 | A dynamic world economy becomes expensive or unstable | Use authored contracts and bounded external demand in the slice; require conservation and multi-year headless soak tests before expansion |
| 8 | Parametric ships/buildings/cranes create combinatorial code, UI, validation, and art | Use curated families, constrained sockets, presets, and automated legal-extreme tests |
| 9 | Precise engineering controls are unusable on phones | Design with snapping, numeric entry, staged placement, large handles, transaction undo, and small-phone usability tests |
| 10 | “AAA” water, coast, ships, and seamless scale are an art/content pipeline risk | Build one final-quality benchmark harbour, record asset hours and frame cost, and approve a finite visual rubric before scaling |

---

## 12. Era recommendation

Choose **1895**, a fixed point inside the 1850–1910 option.

Why it is stronger than 1955–1980 for this slice:

- Steam, rail, iron/steel hulls, dredging, dry docks, cranes, warehouses, and shipyards all matter at once.
- Ships and terminals remain compact enough for the first region and a phone screen.
- Coal, grain, timber, manufactured goods, and mail/general cargo can share a small number of handling chains.
- The port can visibly transform without first solving container-yard scheduling, high-density road traffic, and terminal automation.
- The setting better proves the game’s distinctive harbour-engineering and shipbuilding identity.

Scope boundaries:

- Do not simulate the entire 1850–1910 progression in the slice.
- Do not require a full sailing model.
- Use three mechanical ship archetypes and 5–8 content variants rather than 5–8 separate simulation/art pipelines.
- Treat the scenario as historically inspired unless M0 secures enough historical terrain, shoreline, and infrastructure evidence for a reconstruction claim.

---

## 13. First prototype to implement: “Harbour Pass”

The first prototype is a 15-minute walking skeleton in one approximately 2 × 2 km real coastal test area:

1. Load the preprocessed tile and inspect bathymetry.
2. Accept one off-map coal or timber contract.
3. Show that the preset coastal steamer cannot safely reach the proposed berth.
4. Rent one basic dredging service and deepen a short channel.
5. Reuse spoil to reclaim a small warehouse pad.
6. Place one straight quay and one warehouse.
7. Purchase or configure one preset cargo steamer.
8. Simulate approach, tide/depth validation, berthing, cargo transfer, departure, and payment.
9. Spend the profit on one capacity or efficiency upgrade.
10. Save, reload, and continue with identical authoritative state.

Exit criteria:

- A new player completes the loop on Android and Ubuntu without developer intervention.
- The shallow route fails with a clear reason; the committed dredging project makes that same route valid.
- Cut/fill volume, cash, construction, ship, cargo, contract, and terrain deltas survive save/load.
- A headless replay produces the same economic and event results regardless of render frame rate.
- The release Android build stays inside the named frame, memory, thermal, and interaction budgets for a 30-minute run.
- Save interruption never destroys the last known-good save.
- Shipyard production, global streaming, dynamic world economy, procedural hull geometry, physical sediment transport, and broad customisation are not required.

---

## 14. Initial feature classification

| System | Classification | Initial boundary |
|---|---|---|
| Fixed-clock, headless-capable authoritative simulation | Vertical-slice requirement | Deterministic decisions/events; visuals may use floats |
| One offline-preprocessed real region | Vertical-slice requirement | 10–15 km context, 3–5 km highest-detail editable core |
| Global/regional planet streaming and any-coast start | Full-release requirement | Preserve interfaces only |
| Tiled land/seabed deltas; excavate, dredge, reclaim | Vertical-slice requirement | Dirty-sector recomputation only |
| Quay, breakwater, warehouse, simple rail, one shipyard | Vertical-slice requirement | Curved/freeform families and utilities are later depth |
| Local depth/tide/width/turn/berth navigation | Vertical-slice requirement | No hydrodynamic vessel simulation |
| Global routes and AI port selection | Full-release requirement | Off-map endpoints are enough |
| Three mechanical ship archetypes plus 5–8 content entries | Vertical-slice requirement | Presets remain the normal path |
| Template ship configurator and one yard queue | Vertical-slice requirement | Limited consequential controls |
| Blank-sheet hull geometry/naval architecture | Experimental feature | Research only after presets prove the loop |
| Four cargoes over at most two handling chains | Vertical-slice requirement | Avoid four bespoke logistics simulations |
| Dynamic global economy, politics, competitors, and multi-port company play | Full-release requirement | Contract-led scenario first |
| Basic crane/warehouse presets and two dredger choices | Vertical-slice requirement | Enough to expose compatibility and bottlenecks |
| General building/crane/equipment engineering | Full-release requirement | Expand validated template families |
| Simple tide, weather modifiers, and maintenance siltation | Vertical-slice requirement | Gameplay fields separate from visuals |
| Detailed currents, erosion, flood/storm surge, climate change | Full-release requirement | CFD and high-fidelity sediment are experimental |
| Versioned saves, backups, Android/Linux inputs, quality profiles | Vertical-slice requirement | These constrain architecture and cannot wait |
| Data-driven authored definitions | Vertical-slice requirement | Public mod SDK and compatibility promise later |
| Public modding and custom terrain import | Full-release requirement | Stabilise schemas first |
| Reduced Web edition and cloud sync | Post-release expansion | Do not compromise native simulation |
| Multiplayer/shared economy, naval play, fishing, offshore energy | Post-release expansion | Separate product increments |
| Runtime raw GIS import, CFD, fully procedural ship meshes | Experimental feature | Isolated research spikes only |

---

## Delivery and quality rules

Every implementation ticket must state:

1. Player-facing objective
2. Authoritative data
3. Unity presentation
4. Mobile controls
5. Desktop controls
6. Save requirements
7. Performance limits
8. Tests
9. Failure states and player explanations
10. Feature classification

Definition of done:

- Edit-mode tests pass for pure logic.
- Relevant play-mode and build smoke tests pass.
- Android and Ubuntu builds are exercised.
- Profiler capture stays within the milestone budget.
- Save round-trip and migration impact are tested.
- User-visible invalid states explain the exact violated constraint.
- Documentation/ADR and source attribution are updated.

Visual review is finite and reference-based:

- Approve a small set of target reference images and a benchmark harbour scene.
- Capture fixed cameras at global, regional, harbour, and close-up scales for all three quality profiles.
- A reviewer other than the implementer scores composition, scale, readability, material response, animation, era consistency, artefacts, and frame cost.
- Failed criteria generate bounded tasks and another capture; “utterly perfect” is not itself an acceptance test.
- Human art direction, on-device review, accessibility review, and player testing remain required; agent critique cannot replace them.

Use parallel work only for bounded, independently testable tasks. Integrate through stable interfaces and one owner per subsystem. Commit small coherent changes, keep architecture decisions in `Docs/Decisions/`, and keep source/licence provenance beside the GIS pipeline.

## Decisions required during M0

- Team size, disciplines, budget, and target date
- Exact coastal region, source datasets, licences, CRS, and vertical/tide datums
- Named Android and Ubuntu reference hardware
- Whether Android campaigns must load every desktop-sized save or only share the logical schema
- Exact camera/art references and acceptable historical reconstruction claim
- Final cargo list, three ship mechanics, and 5–8 content variants
- Simulation speed range, expected scenario duration, bankruptcy/win conditions
- Vulkan/OpenGL ES support policy
- Download/cache/offline policy for region data
- Save compatibility and migration support horizon

Defaults in this plan keep work moving until those decisions are made: 1895, Integrated Tycoon Lite, rail, automated manoeuvring, contract-led economy, one offline region, four cargoes, three mechanical ship archetypes, and preset-led engineering.

## Reference notes

- [Unity 6 release support](https://unity.com/releases/unity-6/support)
- [Unity Android requirements and graphics API support](https://docs.unity3d.com/current/Manual/android-requirements-and-compatibility.html)
- [Unity 6 system requirements, including Ubuntu player support](https://docs.unity3d.com/6000.0/Documentation/Manual/system-requirements.html)
- [Unity URP manual](https://docs.unity3d.com/6000.0/Documentation/Manual/universal-render-pipeline.html)
- [Unity Addressables overview](https://docs.unity3d.com/Packages/com.unity.addressables%401.21/manual/AddressableAssetsGettingStarted.html)
