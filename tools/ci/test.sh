#!/bin/bash
# Compiles the game and runs its unit tests, without needing s&box installed. Needs the .NET 11 SDK.
set -euo pipefail
cd "$(dirname "$0")/../.."

[ -f .ci/compiler/GameCompiler.dll ] || tools/ci/build_compiler.sh
dotnet .ci/compiler/GameCompiler.dll code .ci/overshoot.dll
dotnet test tools/ci/unittests --nologo --verbosity quiet "$@"
