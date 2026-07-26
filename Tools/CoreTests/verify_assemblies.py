#!/usr/bin/env python3
"""Verify the Unity assembly-definition graph without needing the Unity editor.

`build-and-test.sh` compiles every .cs file under Assets/Game/Core into a single
DLL. That proves the code is valid C#, but it says nothing about whether the
.asmdef layout is valid: a file can use a type from another assembly that its
.asmdef never references, and the flat build will still succeed while Unity
refuses to compile.

This script closes that gap. It resolves file ownership the way Unity does
(nearest ancestor directory holding an .asmdef), topologically sorts the
assemblies, then compiles each one on its own with only its *declared*
references on the compiler command line. An undeclared dependency therefore
becomes a hard compile error here, exactly as it would in the editor.

Checks performed:
  1. No directory holds more than one .asmdef      (Unity: hard error)
  2. Every reference names an .asmdef that exists  (Unity: unresolved reference)
  3. The reference graph is acyclic                (Unity: circular dependency)
  4. Each assembly compiles against its declared references only
  5. Assemblies with no source files are reported  (Unity emits no DLL for these)

Exit code 0 on success, 1 on any failure.
"""

from __future__ import annotations

import json
import os
import subprocess
import sys
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parents[2]
CORE_ROOT = REPO_ROOT / "Assets" / "Game" / "Core"


class Failure(Exception):
    pass


def discover_sdk() -> tuple[Path, Path, list[str]]:
    """Locate the dotnet binary, csc.dll and the reference assemblies.

    Mirrors build-and-test.sh, but resolves the dotnet binary by absolute path
    rather than relying on the caller having exported it onto PATH.
    """
    dotnet_root = os.environ.get("DOTNET_ROOT")
    if not dotnet_root:
        raise Failure("DOTNET_ROOT is not set (e.g. /tmp/claude-1001/toolchain/dotnet)")
    root = Path(dotnet_root)

    dotnet = root / "dotnet"
    if not dotnet.is_file():
        raise Failure(f"dotnet binary not found at {dotnet}")

    sdks = sorted((root / "sdk").glob("*/"))
    if not sdks:
        raise Failure(f"no SDK found under {root / 'sdk'}")
    csc = sdks[0] / "Roslyn" / "bincore" / "csc.dll"
    if not csc.is_file():
        raise Failure(f"csc.dll not found at {csc}")

    ref_dirs = sorted((root / "packs" / "Microsoft.NETCore.App.Ref").glob("*/ref/net8.0"))
    if not ref_dirs:
        raise Failure("no Microsoft.NETCore.App.Ref pack found")
    refs = [f"-reference:{p}" for p in sorted(ref_dirs[-1].glob("*.dll"))]
    return dotnet, csc, refs


def load_asmdefs() -> dict[str, dict]:
    """Map assembly name -> {dir, references, path}. Fails on duplicate-per-folder."""
    by_dir: dict[Path, list[Path]] = {}
    for path in sorted(CORE_ROOT.rglob("*.asmdef")):
        by_dir.setdefault(path.parent, []).append(path)

    duplicates = {d: ps for d, ps in by_dir.items() if len(ps) > 1}
    if duplicates:
        lines = ["Unity permits at most one .asmdef per folder:"]
        for d, ps in duplicates.items():
            names = ", ".join(p.name for p in ps)
            lines.append(f"  {d.relative_to(REPO_ROOT)}: {names}")
        raise Failure("\n".join(lines))

    assemblies: dict[str, dict] = {}
    for path in sorted(CORE_ROOT.rglob("*.asmdef")):
        try:
            data = json.loads(path.read_text())
        except json.JSONDecodeError as exc:
            raise Failure(f"{path.relative_to(REPO_ROOT)}: invalid JSON: {exc}") from exc
        name = data.get("name")
        if not name:
            raise Failure(f"{path.relative_to(REPO_ROOT)}: missing \"name\"")
        if name in assemblies:
            raise Failure(f"duplicate assembly name {name!r}")
        assemblies[name] = {
            "dir": path.parent,
            "references": list(data.get("references") or []),
            "path": path,
        }
    if not assemblies:
        raise Failure(f"no .asmdef files found under {CORE_ROOT.relative_to(REPO_ROOT)}")
    return assemblies


def assign_sources(assemblies: dict[str, dict]) -> None:
    """Attach each .cs file to the assembly whose dir is its nearest ancestor."""
    owned_dirs = {info["dir"]: name for name, info in assemblies.items()}
    for info in assemblies.values():
        info["sources"] = []

    for cs in sorted(CORE_ROOT.rglob("*.cs")):
        owner = None
        for parent in cs.parents:
            if parent in owned_dirs:
                owner = owned_dirs[parent]
                break
            if parent == CORE_ROOT:
                break
        if owner is None:
            raise Failure(
                f"{cs.relative_to(REPO_ROOT)} is not covered by any .asmdef; "
                "Unity would compile it into the default Assembly-CSharp"
            )
        assemblies[owner]["sources"].append(cs)


def topo_sort(assemblies: dict[str, dict]) -> list[str]:
    """Return assembly names in dependency order; raise on cycles or bad refs."""
    for name, info in assemblies.items():
        for ref in info["references"]:
            if ref not in assemblies:
                raise Failure(
                    f"{name} references {ref!r}, which is not defined under "
                    f"{CORE_ROOT.relative_to(REPO_ROOT)}"
                )

    ordered: list[str] = []
    state: dict[str, int] = {}  # 0 = visiting, 1 = done

    def visit(name: str, stack: list[str]) -> None:
        if state.get(name) == 1:
            return
        if state.get(name) == 0:
            cycle = " -> ".join(stack[stack.index(name):] + [name])
            raise Failure(f"circular assembly reference: {cycle}")
        state[name] = 0
        for ref in sorted(assemblies[name]["references"]):
            visit(ref, stack + [name])
        state[name] = 1
        ordered.append(name)

    for name in sorted(assemblies):
        visit(name, [])
    return ordered


def compile_all(assemblies: dict[str, dict], order: list[str], dotnet: Path,
                csc: Path, bcl_refs: list[str], out_dir: Path) -> list[str]:
    out_dir.mkdir(parents=True, exist_ok=True)
    warnings: list[str] = []

    for name in order:
        info = assemblies[name]
        sources = info["sources"]
        rel = info["dir"].relative_to(REPO_ROOT)
        if not sources:
            warnings.append(f"{name} ({rel}) has no source files; Unity emits no DLL for it")
            print(f"  SKIP  {name:<20} (no sources)")
            continue

        # Only declared references are visible — this is what catches the bugs.
        dep_refs = [f"-reference:{out_dir / (r + '.dll')}" for r in info["references"]]
        cmd = [
            str(dotnet), "exec", str(csc), "-nologo", "-noconfig", "-deterministic",
            "-langversion:12", "-nullable:enable", "-target:library",
            f"-out:{out_dir / (name + '.dll')}",
            *bcl_refs, *dep_refs, *[str(s) for s in sources],
        ]
        proc = subprocess.run(cmd, capture_output=True, text=True)
        if proc.returncode != 0:
            print(f"  FAIL  {name:<20} ({len(sources)} files)")
            detail = (proc.stdout + proc.stderr).strip()
            raise Failure(
                f"{name} does not compile against its declared references "
                f"({', '.join(info['references']) or 'none'}):\n{detail}"
            )
        print(f"  OK    {name:<20} ({len(sources)} files, refs: "
              f"{', '.join(info['references']) or 'none'})")
    return warnings


def main() -> int:
    try:
        dotnet, csc, bcl_refs = discover_sdk()
        assemblies = load_asmdefs()
        assign_sources(assemblies)
        order = topo_sort(assemblies)

        print(f"== Verifying {len(assemblies)} assemblies in dependency order ==")
        out_dir = Path(__file__).resolve().parent / "obj" / "asmverify"
        warnings = compile_all(assemblies, order, dotnet, csc, bcl_refs, out_dir)

        if warnings:
            print("\n== Warnings ==")
            for w in warnings:
                print(f"  {w}")
        print(f"\nAssembly graph OK ({len(order)} assemblies, "
              f"{len(warnings)} warning(s))")
        return 0
    except Failure as exc:
        print(f"\nFAILED: {exc}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    sys.exit(main())
