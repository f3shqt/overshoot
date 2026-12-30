#!/bin/bash
# Write the characters' meshes and poses for riders.py, with the game's own code. Usage: export.sh <output.json>
set -e
root="$(cd "$(dirname "$0")/../.." && pwd)"
work="$(cygpath -u "${TEMP:-/tmp}")/overshoot-riders"; mkdir -p "$work"
sbox="$(cygpath -u "${FACEPUNCH_ENGINE:-C:/Program Files (x86)/Steam/steamapps/common/sbox}")"
fx="$(ls -d "$sbox"/bin/dotnet/shared/Microsoft.NETCore.App/11.* | tail -1)"
csc="$(ls /c/Program\ Files/dotnet/sdk/10.*/Roslyn/bincore/csc.dll | tail -1)"
[ -f "$work/.ready" ] || { cp "$sbox"/bin/managed/Sandbox.*.dll "$sbox"/bin/managed/*.dll "$work/" 2>/dev/null; touch "$work/.ready"; }
wfx="$(cygpath -m "$fx")"; wlib="$(cygpath -m "$work")"; wroot="$(cygpath -m "$root")"
{
  echo "-nologo -target:exe -langversion:preview -nullable:disable -unsafe -nowarn:CS0436,CS1701,CS1702,CS8632"
  echo "-out:\"$wlib/riders-export.dll\""
  for f in "$fx"/System*.dll "$fx"/mscorlib.dll "$fx"/netstandard.dll; do n="${f##*/}"; [[ "$n" == *Native* ]] || echo "-r:\"$wfx/$n\""; done
  for n in System Engine Graphics Physics Filesystem Bind Event Reflection Mounting Audio; do [ -f "$work/Sandbox.$n.dll" ] && echo "-r:\"$wlib/Sandbox.$n.dll\""; done
  for f in Code/Assembly.cs Code/Core/{Facets,Kit}.cs Code/Buggy/BuggyArt.cs Code/Riders/Rider{Look,Pose,Shapes}.cs ArtSource/riders/Export.cs; do echo "\"$wroot/$f\""; done
} > "$work/riders.rsp"
"/c/Program Files/dotnet/dotnet.exe" "$(cygpath -m "$csc")" "@$wlib/riders.rsp"
echo "{\"runtimeOptions\":{\"tfm\":\"net11.0\",\"framework\":{\"name\":\"Microsoft.NETCore.App\",\"version\":\"${fx##*/}\"}}}" > "$work/riders-export.runtimeconfig.json"
"$sbox/bin/dotnet/dotnet.exe" "$wlib/riders-export.dll" "$(cygpath -m "$1")"
