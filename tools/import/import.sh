#!/usr/bin/env bash
# Brings commits from the onehtml-csharp and onerender-csharp repositories into this one, with their history.
#
#   tools/import/import.sh onehtml   <repository> <ref>
#   tools/import/import.sh onerender <repository> <ref>
#
# <repository> is a path or URL; <ref> is a full ref or branch name there, such as refs/remotes/origin/main.
# The source history is rewritten to this repository's layout in a temporary clone (the source is only read) and merged
# into the current branch. The rewrite is deterministic, so a later run adds only the new commits.
# Needs git-filter-repo. Run from the root of a clean checkout of this repository.
set -euo pipefail

[ $# -eq 3 ] || { sed -n 2,9p "$0"; exit 2; }
family=$1
source=$2
ref=$3
root=$(git rev-parse --show-toplevel)

# Where files go that would collide with the other library's. Everything else keeps its path.
# Files under .import/ are build settings and repository files that this repository replaces with its own.
case $family in
  onehtml)
    renames=(
      CHANGELOG.md CHANGELOG.OneHtml.md
      THIRD-PARTY-NOTICES.md notices/OneHtml/THIRD-PARTY-NOTICES.md
      docs/events.md docs/dom-events.md
      docs/building.md docs/building-onehtml.md
      fuzz/run.sh fuzz/run-onehtml.sh
      fuzz/README.md fuzz/README.OneHtml.md
      tools/check-packages.py tools/ci/check-packages-onehtml.py)
    parked=(
      .github/ .gitignore .gitattributes README.md LICENSE-MIT LICENSE-APACHE global.json OneHtml.slnx
      Directory.Build.props Directory.Packages.props src/Directory.Build.props fuzz/Directory.Build.props
      tools/Directory.Build.props)
    ;;
  onerender)
    renames=(
      CHANGELOG.md CHANGELOG.OneRender.md
      THIRD-PARTY-NOTICES.md notices/OneRender/THIRD-PARTY-NOTICES.md)
    parked=()
    ;;
  *) echo "unknown library: $family" >&2; exit 2 ;;
esac

[ -z "$(git -C "$root" status --porcelain)" ] || { echo "the checkout is not clean" >&2; exit 1; }

work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
git init -q "$work/clone"
git -C "$work/clone" fetch -q --no-tags "$source" "$ref:refs/heads/import"
git -C "$work/clone" symbolic-ref HEAD refs/heads/import

args=()
for ((i = 0; i < ${#renames[@]}; i += 2)); do
  args+=(--path-rename "${renames[i]}:${renames[i + 1]}")
done
for path in "${parked[@]}"; do
  args+=(--path-rename "$path:.import/$family/$path")
done
# A rename applies to paths that start with its left side; no listed file name is the prefix of another file.
git -C "$work/clone" filter-repo --quiet --force "${args[@]}" --refs refs/heads/import

git -C "$root" fetch -q --no-tags "$work/clone" "+refs/heads/import:refs/heads/import/$family"

if ! git -C "$root" rev-parse -q --verify HEAD >/dev/null; then
  git -C "$root" reset -q --hard "import/$family"
  echo "started from $family at $(git -C "$root" rev-parse --short HEAD)"
  exit 0
fi

before=$(git -C "$root" merge-base HEAD "import/$family" || true)
if git -C "$root" merge --no-ff --no-commit --allow-unrelated-histories "import/$family"; then :; else
  echo "merge has conflicts"
fi

# Parked files are not kept here. Show what changed in them upstream so it can be applied by hand.
if [ -n "$before" ] && [ -n "$(git -C "$root" diff --name-only "$before" "import/$family" -- .import)" ]; then
  echo "=== upstream changed files this repository replaces; apply what matters by hand:"
  git -C "$root" --no-pager diff "$before" "import/$family" -- .import
fi
if [ -e "$root/.import" ] || [ -n "$(git -C "$root" ls-files -- .import)" ]; then
  git -C "$root" rm -r -q -f --cached --ignore-unmatch .import >/dev/null
  rm -rf "$root/.import"
fi

if [ -n "$(git -C "$root" diff --name-only --diff-filter=U)" ]; then
  echo "=== resolve these, then: git commit"
  git -C "$root" diff --name-only --diff-filter=U
  exit 1
fi
echo "=== merged; review and then: git commit"
