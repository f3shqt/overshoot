#!/bin/bash
# Builds a compiler for the game from s&box's public source, at the commit in engine.commit.
set -euo pipefail
cd "$(dirname "$0")/../.."
engine=.ci/engine

rm -rf "$engine" .ci/compiler
git init --quiet "$engine"
git -C "$engine" remote add origin https://github.com/Facepunch/sbox-public.git
git -C "$engine" sparse-checkout set --no-cone '/engine/' '!/engine/Tests/'
git -C "$engine" fetch --quiet --depth 1 --filter=blob:none origin "$(cat tools/ci/engine.commit)"
git -C "$engine" checkout --quiet FETCH_HEAD
git -C "$engine" apply "$PWD/tools/ci/engine.patch"

dotnet run --file tools/ci/bindings.cs -- "$engine/engine"
dotnet build tools/ci/compiler --nologo --verbosity quiet -p:TreatWarningsAsErrors=false

# Native libraries, only needed to run the engine. Without them the cache stays small.
rm -rf .ci/compiler/runtimes
