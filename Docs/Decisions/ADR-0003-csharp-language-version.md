# ADR-0003 — C# language version and the `IsExternalInit` shim

**Status:** Accepted
**Date:** 2026-07-27
**Supersedes:** nothing
**Related:** ADR-0001 (determinism and units)

## Context

ADR-0001 models domain quantities as `readonly record struct` — `Money`,
`Mass`, `Volume`, `ElevationCm`, `SimTick`, the typed IDs, `TileAddress`,
`NavCell`, `NavigationProfile`. The value-semantics, structural equality and
concise declarations are load-bearing for determinism work: the canonical state
hash and the save round-trip both rely on structural equality being correct by
construction rather than hand-written.

`record struct` is a **C# 10** feature. Unity 6000.5.5f1 compiles user
assemblies at **`langversion:9.0`**.

This was not discovered until the project was first opened in the real editor.
The `Tools/CoreTests` harness compiles with `csc` directly and had been passing
`-langversion:12` against `net8.0` reference assemblies. All 110 tests passed
against code the editor could not build. The first real editor import produced
**69 compile errors** in `Assets/Game`:

- `CS8773: Feature 'record structs' is not available in C# 9.0`
- `CS0518: Predefined type 'System.Runtime.CompilerServices.IsExternalInit' is
  not defined or imported`

The second error is separate from the language version: `init` accessors and
positional records lower to a modreq on `IsExternalInit`, which ships in .NET 5+
but not in the `netstandard2.1` profile Unity compiles against.

## Options considered

1. **Rewrite the domain types as plain `readonly struct`.**
   Universally compatible, no compiler flags. Costs roughly fifteen types'
   worth of hand-written `Equals`, `GetHashCode`, `==`, `!=` and `ToString`.
   Rejected primarily because hand-rolled equality on the exact types the
   determinism guarantees depend on is a poor risk trade: the compiler-generated
   implementations are currently correct and tested, and replacing them by hand
   introduces a class of silent bug (a field omitted from `GetHashCode`) that
   the existing tests would not reliably catch.

2. **Raise the language version via `Assets/csc.rsp` and supply the shim.**
   Chosen. Verified empirically: Unity honours `-langversion:10` from
   `Assets/csc.rsp`, and errors dropped from 69 to 0.

## Decision

- `Assets/csc.rsp` contains `-langversion:10`.
- Each assembly whose types use records or `init` declares an internal
  `System.Runtime.CompilerServices.IsExternalInit`. Four copies exist:
  `Ship.Domain`, `Ship.Geography`, `Ship.Navigation`, `Ship.Simulation`.
  `Ship.Persistence` uses no such types and has no copy.
- The shim is guarded by `#if UNITY_5_3_OR_NEWER`, **not** by a framework
  check. Unity compiles each assembly separately, so every assembly needs its
  own copy; the test harness compiles all of Core flat into a single DLL, where
  four copies collide with `CS0101`, and targets `net8.0`, which supplies the
  real type. Guarding on the Unity symbol gives each compiler what it needs.
- `Tools/CoreTests` now compiles at `-langversion:10` to match Unity.

## Consequences

**Accepted risk.** `Assets/csc.rsp` is a supported Unity mechanism for passing
extra compiler arguments, but raising the language version beyond what Unity
officially supports is not something Unity guarantees. A future editor upgrade
could ignore the flag or reject C# 10 constructs outright. The failure mode is
loud — the project stops compiling — not silent, which is what makes the risk
tolerable.

**Exit path.** If the override stops working, option 1 becomes forced: convert
the affected types to `readonly struct` with explicit equality. That work is
mechanical and confined to the type declarations; no call site changes, because
the public surface (constructors, properties, operators) is identical either
way. Add equality tests covering every field before starting, since the
compiler will no longer be generating those members.

**Do not use C# 11+ constructs.** The override is set to 10 deliberately, not
`latest`. Raising it further widens the gap with Unity's supported baseline for
no current benefit.

## BCL surface: `netstandard2.1`, not `net8.0`

Raising the language version fixed the syntax. It does not widen the available
API surface. Unity compiles against `netstandard2.1`; anything added to the BCL
in .NET 5 or later is unavailable regardless of language version.

Three such APIs had already been used, and each was caught only by the editor:

| API | Added in | Was used by | Replacement |
|---|---|---|---|
| `SHA256.HashData(byte[])` | .NET 5 | `StateHash` | `using var sha = SHA256.Create(); sha.ComputeHash(...)` |
| `Convert.ToHexString` | .NET 5 | `StateHash` | Local uppercase hex loop, byte-identical output |
| `PriorityQueue<TElement,TPriority>` | .NET 6 | `PathFinder` open set | `PathFinder.OpenSet`, a hand-written binary min-heap |

The `PriorityQueue` replacement is the one to be careful with. Its ordering must
stay lexicographic on `(f, h, cellIndex)`: `cellIndex` is unique per cell, so no
two entries compare equal and the pop order is fully determined. A heap ordered
on `f` alone would still find optimal-cost paths while returning a *different
corridor* between runs, which would break replay without failing a cost-based
assertion. `FindPath_IsDeterministicAcrossRepeatedRuns` is the test that guards
this.

When adding code to `Assets/Game/Core`, prefer APIs that predate .NET 5. The
test harness will not tell you — it compiles against `net8.0` reference
assemblies and accepts all three of the above.

## The wider lesson, recorded deliberately

A test harness that does not match the target compiler will report success on
code that cannot ship. This one differed in language version *and* reference
assemblies, and hid a whole-project compile failure behind 110 green tests.

`Tools/CoreTests` is now aligned on language version. It is **still not** a
substitute for the editor: it targets `net8.0` reference assemblies rather than
Unity's `netstandard2.1` profile, so an API present in one and absent in the
other will still slip through. Opening the project in Unity remains the only
authoritative check that `Assets/Game` compiles, and should be run before any
change to the domain assemblies is considered done.
