#!/bin/bash
# Offline logic checks: compiles Code/Core plus the files listed in Checks/include.txt and runs Checks/*.cs.
# Usage: Tools/logic.sh <name> [filter]     Takes a few seconds. <name> keeps parallel runs apart.
set -e
root="$(cd "$(dirname "$0")/.." && pwd)"; cd "$root"
lib="$(cygpath -u "${CHECK_ROOT:-${TEMP:-/tmp}/overshoot-checks}")/logic-lib"; mkdir -p "$lib"
sbox="$(cygpath -u "${FACEPUNCH_ENGINE:-C:/Program Files (x86)/Steam/steamapps/common/sbox}")"
fx="$(ls -d "$sbox"/bin/dotnet/shared/Microsoft.NETCore.App/11.* | tail -1)"
csc="$(ls /c/Program\ Files/dotnet/sdk/10.*/Roslyn/bincore/csc.dll | tail -1)"
[ -f "$lib/.ready" ] || { cp "$sbox"/bin/managed/*.dll "$lib/"; touch "$lib/.ready"; }
wfx="$(cygpath -m "$fx")"; wlib="$(cygpath -m "$lib")"; wroot="$(cygpath -m "$root")"; id="checks-${1:?name}"
{
  echo "-nologo -target:exe -langversion:preview -nullable:disable -unsafe -nowarn:CS0436,CS1701,CS1702,CS8632,CS0649,CS0169,CS0414"
  echo "-out:\"$wlib/$id.dll\""
  for f in "$fx"/System*.dll "$fx"/mscorlib.dll "$fx"/netstandard.dll; do n="${f##*/}"; [[ "$n" == *Native* ]] || echo "-r:\"$wfx/$n\""; done
  for n in System Engine Graphics Physics Filesystem Bind Event Reflection Mounting Audio; do [ -f "$lib/Sandbox.$n.dll" ] && echo "-r:\"$wlib/Sandbox.$n.dll\""; done
  echo "\"$wroot/Code/Assembly.cs\""
  for f in Code/Core/{Piece,Solids,Pads,Ground,Change,Course,WorldPreset,Facets}.cs Checks/*.cs $(grep -v '^#' Checks/include.txt | tr -d '\r'); do echo "\"$wroot/$f\""; done
} > "$lib/$id.rsp"
"/c/Program Files/dotnet/dotnet.exe" "$(cygpath -m "$csc")" "@$wlib/$id.rsp"
echo "{\"runtimeOptions\":{\"tfm\":\"net11.0\",\"framework\":{\"name\":\"Microsoft.NETCore.App\",\"version\":\"${fx##*/}\"}}}" > "$lib/$id.runtimeconfig.json"
"$sbox/bin/dotnet/dotnet.exe" "$wlib/$id.dll" "${@:2}"
