#!/usr/bin/env bash
# Builds and runs the Ship.Core test suite WITHOUT MSBuild or NuGet.
#
# Why: this environment's sandbox makes /tmp read-only outside a few allow-listed subdirectories,
# and the .NET runtime's named-mutex implementation on Linux unconditionally tries to mkdir a
# scratch directory directly under /tmp (ignoring $TMPDIR) the first time any named
# Mutex/Semaphore is created. NuGet's RestoreTask always constructs a "NuGet-Migrations" named
# Mutex, so *every* `dotnet restore` / `dotnet build` / `dotnet add package` fails with:
#   System.IO.IOException: The system cannot open the device or file specified. : 'NuGet-Migrations'
# even for a project with zero PackageReferences. This is a sandbox filesystem restriction, not a
# network restriction - xunit et al. are unreachable as a symptom of the same root cause, not the
# cause itself.
#
# Workaround: compile directly with the Roslyn compiler (csc.dll, ships inside the SDK) against the
# SDK's local reference-assembly packs, and run the resulting DLL with `dotnet exec` plus a
# hand-written runtimeconfig.json. This entirely bypasses MSBuild and NuGet, so it is unaffected by
# either restriction. If a future environment can run NuGet/MSBuild normally, this project could be
# converted to a standard `dotnet test` + xunit setup with no changes to the source layout - the
# .cs files under Assets/Game/Core are plain, dependency-free C# and compile either way.
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/../.." && pwd)"
CORE_SRC="$REPO_ROOT/Assets/Game/Core"
TEST_SRC="$SCRIPT_DIR"
OUT_DIR="$SCRIPT_DIR/obj"

: "${DOTNET_ROOT:?Set DOTNET_ROOT to the .NET SDK install, e.g. /tmp/claude-1001/toolchain/dotnet}"
export PATH="$DOTNET_ROOT:$PATH"
export DOTNET_CLI_TELEMETRY_OPTOUT=1
export DOTNET_NOLOGO=1

# dotnet needs a writable "CLI home" for its sentinel files; default to a scratch dir if the caller
# hasn't already pointed HOME/DOTNET_CLI_HOME somewhere writable.
: "${DOTNET_CLI_HOME:=${TMPDIR:-/tmp}/ship-dotnet-home}"
export DOTNET_CLI_HOME
export HOME="$DOTNET_CLI_HOME"
mkdir -p "$DOTNET_CLI_HOME/.dotnet"

SDK_VERSION="$(basename "$(ls -d "$DOTNET_ROOT"/sdk/*/ | head -n1)")"
# Pre-create the first-time-use sentinel so `dotnet exec` never invokes
# DotnetFirstTimeUseConfigurer.Configure() -> NuGet.Common.Migrations.MigrationRunner.Run(), which is
# what constructs the "NuGet-Migrations" named Mutex described above. `dotnet exec` never touches
# NuGet at all, so this is just avoiding an unrelated unconditional first-run check.
touch "$DOTNET_CLI_HOME/.dotnet/${SDK_VERSION}.dotnetFirstUseSentinel"
touch "$DOTNET_CLI_HOME/.dotnet/${SDK_VERSION}.toolpath.sentinel"

RUNTIME_VERSION="$(basename "$(ls -d "$DOTNET_ROOT"/shared/Microsoft.NETCore.App/*/ | sort -V | tail -n1)")"
REF_DIR="$DOTNET_ROOT/packs/Microsoft.NETCore.App.Ref/$RUNTIME_VERSION/ref/net8.0"
if [ ! -d "$REF_DIR" ]; then
  # Fall back to whatever single ref pack version is installed.
  REF_DIR="$(ls -d "$DOTNET_ROOT"/packs/Microsoft.NETCore.App.Ref/*/ref/net8.0 | head -n1)"
fi
CSC="$DOTNET_ROOT/sdk/$SDK_VERSION/Roslyn/bincore/csc.dll"

rm -rf "$OUT_DIR"
mkdir -p "$OUT_DIR"

mapfile -t REF_ARGS < <(ls "$REF_DIR"/*.dll | sed 's/^/-reference:/')

# Structural check first. The flat compile below globs every .cs under Core into
# a single DLL, so it cannot detect an .asmdef that is misplaced, duplicated in a
# folder, or missing a reference its code actually uses. verify_assemblies.py
# compiles each assembly in isolation against only its declared references and
# catches exactly those cases. Set SKIP_ASMDEF_VERIFY=1 to bypass.
if [ "${SKIP_ASMDEF_VERIFY:-0}" != "1" ]; then
  python3 "$SCRIPT_DIR/verify_assemblies.py"
fi

mapfile -t CORE_SOURCES < <(find "$CORE_SRC" -name '*.cs' | sort)
if [ "${#CORE_SOURCES[@]}" -eq 0 ]; then
  echo "No source files found under $CORE_SRC" >&2
  exit 1
fi

echo "== Compiling Ship.Core (${#CORE_SOURCES[@]} files) =="
dotnet exec "$CSC" -nologo -noconfig -deterministic -langversion:12 -nullable:enable \
  -target:library -out:"$OUT_DIR/Ship.Core.dll" \
  "${REF_ARGS[@]}" "${CORE_SOURCES[@]}"

mapfile -t TEST_SOURCES < <(find "$TEST_SRC/Framework" "$TEST_SRC/Tests" -name '*.cs' | sort)
if [ "${#TEST_SOURCES[@]}" -eq 0 ]; then
  echo "No test source files found under $TEST_SRC" >&2
  exit 1
fi

echo "== Compiling CoreTests (${#TEST_SOURCES[@]} files) =="
dotnet exec "$CSC" -nologo -noconfig -deterministic -langversion:12 -nullable:enable \
  -target:exe -out:"$OUT_DIR/CoreTests.dll" \
  -reference:"$OUT_DIR/Ship.Core.dll" \
  "${REF_ARGS[@]}" "${TEST_SOURCES[@]}"

cat > "$OUT_DIR/CoreTests.runtimeconfig.json" <<EOF
{
  "runtimeOptions": {
    "tfm": "net8.0",
    "framework": {
      "name": "Microsoft.NETCore.App",
      "version": "$RUNTIME_VERSION"
    }
  }
}
EOF

echo "== Running CoreTests =="
dotnet exec "$OUT_DIR/CoreTests.dll"
