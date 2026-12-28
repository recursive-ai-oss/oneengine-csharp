#!/usr/bin/env bash
# Packs every library as a numbered development build into a local feed folder:
#   tools/pack.sh <feed folder> [label]      -> 1.17.0-engine[.label].N, N one above the highest already there
# Package validation is off here: tools/api/compat.sh reports the API differences.
set -euo pipefail
feed=$(mkdir -p "$1" && cd "$1" && pwd)
cd "$(dirname "$0")/.."
prefix=1.17.0
suffix=engine${2:+.$2}
last=$(ls "$feed" | sed -nE "s/^RecursiveAI\.[A-Za-z.]+\.${prefix//./\\.}-${suffix//./\\.}\.([0-9]+)\.nupkg$/\1/p" | sort -n | tail -1)
version=$prefix-$suffix.$((${last:-0} + 1))
dotnet pack OneEngine.slnx -c Release -p:VersionPrefix=$prefix -p:VersionSuffix="$suffix.$((${last:-0} + 1))" \
  -p:EnablePackageValidation=false -o "$feed" -m:4
echo "packed $version into $feed"
