# ADR-0001: Integer authoritative units, RNG-stream policy, and the scope of "deterministic"

- **Status:** Accepted
- **Date:** 2026-07-26
- **Scope:** `Ship.Domain`, `Ship.Geography`, `Ship.Simulation`, `Ship.Persistence` (the pure-C# authoritative core; PLAN.md section 2)

## Context

PLAN.md section 3 ("Time and determinism") requires:

- One integer simulation clock, with local (5 Hz), operational (1 sim-minute), and strategic
  (1 sim-day) cadences derived from it.
- "Money, time, mass, volume, inventory, elevation, and design limits use explicit integer units
  ... Integer arithmetic only - no float/double in authoritative quantities."
- "Random systems use named seeded streams and stable iteration order."
- "Cross-platform tests require the same decisions, event order, inventories, cash, and quantized
  spatial state. Visual floating-point output need not be bit-identical."

This game ships on both Android (ARM64 IL2CPP/Mono) and Ubuntu (Mono/IL2CPP desktop), and the
vertical-slice exit criteria (PLAN.md section 13) require "a headless replay [to] produce the same
economic and event results regardless of render frame rate." That is a strong cross-runtime,
cross-architecture, cross-frame-rate reproducibility requirement for authoritative state, and a much
weaker (effectively absent) requirement for presentation.

## Decision 1: Integer units everywhere in authoritative state

Every authoritative quantity (`Assets/Game/Core/Domain/Units.cs`) is a `readonly record struct`
wrapping a single integer field, with all arithmetic operators wrapped in an explicit `checked`
block:

| Type | Backing | Unit |
|---|---|---|
| `Money` | `long` | minor units (cents) |
| `Mass` | `long` | whole kilograms |
| `Volume` | `long` | whole litres (cubic decimetres) |
| `ElevationCm` | `int` | signed centimetres (matches PLAN.md section 4's tile elevation encoding) |
| `SimTick` | `long` | ticks of the single authoritative `SimClock` |

**Why not float/double:** IEEE-754 floating point arithmetic is not required to (and in practice
does not) produce bit-identical results across different CPUs, compilers, optimisation levels, and
especially different JIT/AOT backends - which is exactly the Mono-vs-IL2CPP, ARM64-vs-x86_64 split
this project ships across. A single `0.1 + 0.2` rounding difference in an accumulated economic total,
compounded over a play session, is enough to desynchronise a "same commands -> same state" replay
or make a save produced on one platform hash differently from the same state loaded on another. Fixed
-point/integer arithmetic with explicit units has none of that ambiguity: two's-complement integer
addition is bit-for-bit identical on every platform this project targets, full stop.

**Why `checked` always, not compiler-flag-`/checked`:** relying on a project-wide compiler switch
(MSBuild's `CheckForOverflowUnderflow`) would make these types silently unsafe the moment anyone
builds a `.csproj` without that switch set - including, plausibly, a future Unity player build profile
nobody thought to audit. Wrapping every operator body in `checked(...)` makes the guarantee a property
of the type itself, portable into Unity untouched, and independent of any build configuration.
Overflow throws `OverflowException` rather than wrapping, because a silently wrapped `Money` value is
a worse failure mode than a crash: it corrupts the economy without an obvious symptom, whereas a crash
is loud, immediate, and diagnosable. `Ship.CoreTests.Tests.UnitsTests` exercises the overflow guard for
every unit type.

**Consequence for IDs too:** every stable identifier (`VesselId`, `BerthId`, `ContractId`, `TileId`,
`DefinitionId`, `Assets/Game/Core/Domain/Ids.cs`) is a distinct `readonly record struct` wrapping a
`ulong`, not a raw `int`/`long`. This is not a determinism requirement so much as a correctness one -
it makes it a compile error to pass a `BerthId` where a `VesselId` is expected - but it follows the
same "make the invariant a property of the type" philosophy.

## Decision 2: RNG-stream policy

`System.Random` is never used for authoritative decisions. `Assets/Game/Core/Domain/DeterministicRandom.cs`
implements SplitMix64 (Vigna, a small, fully specified, pure-integer PRNG with no allocation and no
platform-dependent state) as the sole authoritative random source.

**Why not `System.Random`:** its algorithm is a documented *behavioural* contract (uniform
distribution, reproducible for a given seed) but not a documented *bit-exact sequence* contract across
.NET implementations, and this project runs on at least two independent runtimes (Mono and IL2CPP)
that do not share a code base for it. Depending on an implementation detail that has changed across
.NET versions in the past (and is not contractually pinned) is precisely the kind of fragility this
project cannot afford for authoritative decisions such as contract generation, weather, or dredging
outcomes.

**Named seeded streams:** `RandomStreams.Create(campaignSeed, streamName)` derives an independent
`DeterministicRandom` per named stream by folding the campaign seed and stream name through FNV-1a-64
(`Assets/Game/Core/Domain/Hashing.cs`). Concretely this means a "weather" stream and a "sediment"
stream started from the same campaign seed are statistically independent of each other, and - the
important property - adding, removing, or reordering draws from one named stream never perturbs any
other named stream's sequence. Without this, an unrelated code change to (say) weather rolls could
silently reshuffle every dredging outcome for the rest of the campaign, which would be very difficult
to diagnose. `Ship.CoreTests.Tests.DeterministicRandomTests` covers same-seed reproducibility,
different-seed divergence, and stream independence.

**Stable iteration order:** every store that can be iterated for hashing or serialization
(`VesselStore.AllOrdered()`, `CargoContractStore.AllOrdered()`, `TerrainDeltaStore.EnumerateTouchedBlocks()`)
exposes an explicitly sorted-by-id enumeration rather than relying on `Dictionary<TKey,TValue>`'s
insertion-order-ish enumeration order, which is an implementation detail, not a contract, and has
changed between .NET versions before.

## Decision 3: What "deterministic" promises, and what it explicitly does not

**Promised (and tested):**

- Given the same starting definitions/content-version hash, the same campaign seed, and the same
  ordered command stream applied at the same absolute tick numbers, the authoritative `WorldState`
  reaches an identical canonical state (`Ship.Simulation.StateHash.Compute`), *regardless of how the
  intervening ticks were batched* - one `AdvanceTicks(1, ...)` call per tick and one
  `AdvanceTicks(N, ...)` call covering the same span produce byte-identical results, because
  `SimClock.AdvanceTicks` always processes ticks one at a time internally
  (`Assets/Game/Core/Simulation/SimClock.cs`). This is what "render frame rate never changes results"
  cashes out to at the clock level: however many ticks a slow frame or a fast-forwarded frame decides
  to submit, the simulation's own loop is the only thing that determines the outcome.
- `StateHash` covers exactly the fields PLAN.md section 3 names as required to agree cross-platform:
  the tick counter, cash, the sorted vessel/contract stores, and a fingerprint of every touched terrain
  delta block (`Ship.Geography.TerrainDeltaStore.ComputeFingerprint`). See
  `Ship.CoreTests.Tests.DeterminismTests` for the batching-independence test and
  `Ship.CoreTests.Tests.SaveRoundTripTests` for the save/load identity test.
- A save written on one run and loaded back (even after an ordered schema migration) reconstructs a
  `WorldState` with an identical `StateHash` to the state that was saved
  (`Ship.CoreTests.Tests.SaveRoundTripTests`, `MigrationTests`).

**Explicitly NOT promised:**

- Bit-identical visual/presentation floats. Camera positions, mesh vertex positions, particle
  simulation, water shaders, and any other `Ship.Unity.Presentation`-side float math are entirely out
  of `StateHash`'s scope and are not required to match across platforms, quality profiles, or even two
  runs on the same machine. PLAN.md section 3 says this explicitly ("Visual floating-point output need
  not be bit-identical") and section 9 reinforces it for quality profiles ("Desktop may use denser
  presentation meshes ... It must not use a different authoritative terrain/nav resolution").
- Wall-clock timing. Two runs of the same command stream are not required to take the same amount of
  real time, only to reach the same tick-indexed state.
- Anything not reachable through a command. Direct field mutation of `WorldState` outside
  `CommandPipeline.Apply` is not part of this contract (and nothing in this codebase does that -
  `Apply` is the only writer).
- Forward migration compatibility beyond the registered chain. `WorldBinMigrationRunner` fails loudly
  (`SaveMigrationException`) rather than guessing when no ordered path connects a save's schema version
  to the current one; see Decision 4.

## Decision 4: Migration and corruption are part of the determinism story, not separate from it

A save is only as trustworthy as its ability to reproduce the exact state it captured. Two structural
choices follow from that:

- **Ordered `N -> N+1` migrations only** (`Assets/Game/Core/Persistence/Migrations.cs`). There is no
  "migrate straight from very old to current" shortcut; `WorldBinMigrationRunner` walks the registered
  chain one version at a time and throws if any link is missing, so a gap in migration coverage is a
  loud startup failure, not a silently wrong load.
- **Checksummed entries, not trust-on-read** (`Assets/Game/Core/Persistence/SaveContainer.cs`).
  `manifest.json` records a SHA-256 per entry; `Load` recomputes and compares before decoding anything,
  so a single flipped disk byte is caught as `SaveCorruptionException` naming the specific entry, never
  silently decoded into a subtly wrong `WorldState`. `Save` itself writes to a temporary sibling,
  validates that temp file by loading it back, rotates backups, and only then atomically replaces the
  target path - so an interrupted save can damage only the temp file, never the last known-good save.

## Consequences

- Every new authoritative field must use one of the integer unit types above (or a new one following
  the same `checked`-operator pattern) - never a bare `float`/`double`/unwrapped `int`.
- Every new source of randomness that affects authoritative state must go through
  `RandomStreams.Create` with a distinct stream name - never `System.Random`, never
  `Guid.NewGuid()`-derived values, never wall-clock-seeded state.
- `StateHash.Compute` must be extended whenever a new store is added to `WorldState`, in sorted
  order, or determinism tests will pass vacuously without actually covering the new state.
- This ADR's guarantees apply only to `Ship.Domain`/`Ship.Geography`/`Ship.Simulation`/`Ship.Persistence`.
  `Ship.Unity.Presentation` and `Ship.Unity.UI` are free to use ordinary floats and are not expected to
  be tested for cross-platform bit-exactness.
