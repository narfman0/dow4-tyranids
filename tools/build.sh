#!/usr/bin/env bash
# Build the plugin into build/DoW4Tyranids/. Refs = dow4-mods/ref (game BepInEx core + interop).
set -euo pipefail
ROOT=$(cd "$(dirname "$0")/.." && pwd)
S=${DOW4_SCRATCH:-$HOME/.hermes/cache/scratch}
export DOTNET_ROOT=$S/dotnet9 PATH=$S/dotnet9:$PATH DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
REF=${DOW4_REF:-$ROOT/../dow4-mods/ref}
dotnet build "$ROOT/plugin" -c Release -p:RefDir="$REF" -o "$ROOT/build/DoW4Tyranids" -v q -nologo "$@"
