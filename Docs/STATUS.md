# Status — 2026-07-27

Snapshot at the end of the first build session. Branch `feat/core-gis-foundation`,
16 commits ahead of `main`, nothing pushed.

## The honest summary

**There is no game.** No vessels, no economy loop, no input beyond a fixed camera.
Nothing is playable.

What exists is a tested foundation and one thing you can look at: a scene showing
real EMODnet bathymetry for Lorient. Milestone M0 is close to complete; a little
M1 work has started.

## What works

| Area | State |
|---|---|
| Simulation core | Deterministic clock, typed integer units, command pipeline, terrain deltas, versioned save/load with migrations |
| Navigation | Clearance-aware water grid, discrete tidal windows, deterministic A\*, corridor cache |
| GIS pipeline | Reproducible EMODnet fetch + tile encoder, Lorient and Brest, byte-identical from cache |
| Tile decoding | C# reader for the binary format, content hash verified, backs `IBaseElevationSource` |
| Unity bridge | `SimulationHost` advances the sim in whole ticks from the frame loop |
| Presentation | `TerrainMeshBuilder` + `TerrainTileView` render a tile; `Harbour.unity` scene generated from code |

### Tests

| Suite | Count | Runner |
|---|---|---|
| Core (headless) | 122 | `Tools/CoreTests/build-and-test.sh` |
| Unity PlayMode | 22 | `Unity -runTests -testPlatform PlayMode` |
| Unity EditMode | 6 | `Unity -runTests -testPlatform EditMode` |

## How to see it

```
Tools/GisPipeline          # generate tiles first — out/ is gitignored
Assets/Scenes/Harbour.unity
```

Regenerate the scene with **Ship → Rebuild Harbour Scene**, or headlessly:

```
Unity -batchmode -quit -projectPath . \
      -executeMethod Ship.Editor.Gis.HarbourSceneBuilder.Build
```

Without pipeline output the scene still opens; the terrain object is empty and
logs a warning naming the missing path.

## What this session learned the hard way

Recorded because each cost real time and would cost it again.

**A test harness that doesn't match the target compiler reports success on code
that cannot ship.** `Tools/CoreTests` was compiling at `-langversion:12` against
`net8.0` reference assemblies; Unity uses `langversion:9.0` against
`netstandard2.1`. 110 green tests were hiding a 69-error whole-project compile
failure. Language version is now aligned, but the reference assemblies still
differ — see [ADR-0003](Decisions/ADR-0003-csharp-language-version.md). **Opening
the project in Unity is the only authoritative check.**

**Unity exits 0 on wrong results.** It wrote a 7.3 MB scene with all 65,536
vertices baked into the YAML, and would equally have written one with the camera
aimed at empty sky. Exit code proved a poor signal repeatedly; the EditMode tests
assert the scene graph instead.

**Tests that skip silently are worse than no tests.** The tile decoder tests had
one path segment too many and every one returned early — twelve green tests
asserting nothing. They now announce the skip. The moment they actually ran they
caught a real bug (layer offsets are absolute, not payload-relative), which is
also why they read the pipeline's real output rather than a fixture written by
the same C# code.

**Assembly boundaries need their own check.** Two `.asmdef` files sat in the same
folder — a hard Unity error — while the flat test build compiled everything into
one DLL and never noticed. `Tools/CoreTests/verify_assemblies.py` now compiles
each assembly against only its declared references.

## Known gaps

- **No water surface.** The seabed renders as dry land. This is the largest
  visual gap and the next thing worth doing.
- **Tile loading uses a loose project-relative path.** Works in the editor, fails
  in a player build because `Tools/` is not packaged. Addressables streaming is
  M1 work per `PLAN.md` §4.
- **Land vertical datum unresolved** — undocumented upstream, recorded as
  `UNSPECIFIED_SOURCE_MOSAIC` rather than assumed
  ([ADR-0002](Decisions/ADR-0002-geographic-sources-and-datums.md)).
- **Tide datum compatibility unverified**, same ADR.
- **2 of ~8 layer types populated** in the pipeline.
- **Source resolution ≈115 m on an 8 m grid** — fine detail is interpolation.
- **No CI, no player builds.** Both outstanding for M0.
- **`SimulationHost.CreatePlaceholderTide` is not a prediction** — plausible
  numbers for a ~4 m semidiurnal range, not harmonic constituents for Lorient.

## Environment notes

The sandbox needed four filesystem and network grants before Unity would run:
`/tmp` writable (the licence daemon's sockets live there), `allowAllUnixSockets`
(Linux seccomp cannot scope sockets by path the way macOS can), write access to
`~/.cache/Unity` and `~/.cache/unity3d`, and the Unity package CDN hosts.

`allowAllUnixSockets: true` is broader than ideal — it permits every Unix socket,
not just Unity's. Worth reverting when Unity work pauses.

Git identity is supplied via `GIT_AUTHOR_*` / `GIT_COMMITTER_*` environment
variables, because `.git/config.lock` is masked in the sandbox and `git config`
cannot write. Commits from a shell without those variables set will fail with an
unknown-identity error.

## Next

1. Water surface at tide level, driven by `SimulationHost.CurrentTideLevel` so
   the rendered waterline and the navigation depth check agree by construction.
2. Camera navigation — pan and zoom, so the terrain can be explored.
3. Vessel state and path following, which is the first step toward anything
   playable.
