#!/usr/bin/env bash
# Public API differences between released packages and the current build.
#   tools/api/compat.sh <folder of old .nupkg files> <folder of new .nupkg files> [folder of dependency .dll files...]
# Each package in the old folder is compared with the same package in the new one. Needs Microsoft.DotNet.ApiCompat.Tool
# (set APICOMPAT to its path when it is not on PATH).
set -euo pipefail
old=$1 new=$2
shift 2
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT
mkdir "$tmp/old" "$tmp/new"
for f in "$old"/*.nupkg; do unzip -qjo "$f" 'lib/net10.0/*.dll' -d "$tmp/old"; done
for f in "$new"/*.nupkg; do unzip -qjo "$f" 'lib/net10.0/*.dll' -d "$tmp/new"; done
refs=$(dotnet --list-runtimes | sed -nE 's/^[A-Za-z.]+ (10[^ ]*) \[(.*)\]$/\2\/\1/p' | paste -sd,)
for d in "$@"; do refs=$refs,$d; done
status=0
for left in "$tmp"/old/*.dll; do
  name=$(basename "$left")
  [[ -f $tmp/new/$name ]] || { echo "== $name is not built any more"; status=1; continue; }
  echo "== $name"
  "${APICOMPAT:-apicompat}" -l "$left" -r "$tmp/new/$name" --lref "$tmp/old,$refs" --rref "$tmp/new,$refs" 2>&1 || status=1
done
exit $status
