#!/bin/bash
# Compile a private copy of the project, so several people can check at once. Usage: Tools/check.sh <name>
set -e
root="$(cd "$(dirname "$0")/.." && pwd)"
name="${1:?name}"
out="$(cygpath -u "${CHECK_ROOT:-${TEMP:-/tmp}/overshoot-checks}")/build-$name/overshoot"
mkdir -p "$out"
rm -rf "$out/Code" "$out/Editor" "$out/ProjectSettings"
mkdir -p "$out/Editor"; cp -r "$root/Code" "$root/ProjectSettings" "$root/overshoot.sbproj" "$out/"
mkdir -p "$out/Assets"
engine="${FACEPUNCH_ENGINE:-/c/Program Files (x86)/Steam/steamapps/common/sbox}"
cd "$(cygpath -u "$engine")/bin/managed"
./ProjectBuild.exe --project "$(cygpath -w "$out/overshoot.sbproj")" 2>&1 | grep -v -i "^\s*$" | tail -${2:-60}
