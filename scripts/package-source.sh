#!/usr/bin/env bash
# Builds the source zip handed in to the course and checks it. It is not the app release users download.
#
#   scripts/package-source.sh [REF] [OUT]   REF defaults to HEAD, OUT to artifacts/mindweave-source-<sha>.zip
#
# Uses git archive, so only committed, tracked files go in: no bin/obj, run data or local settings by construction.
# The checks still look, so a file committed by mistake is caught. The package is written beside OUT and takes its
# name only when every check passes; when one fails, nothing is left at OUT and the script exits non-zero.
set -euo pipefail

ROOT="$(git -C "$(dirname "$0")" rev-parse --show-toplevel)"
REF="${1:-HEAD}"
SHA="$(git -C "$ROOT" rev-parse --short "$REF")"
OUT="${2:-$ROOT/artifacts/mindweave-source-$SHA.zip}"
LIMIT=$((10 * 1024 * 1024))
mkdir -p "$(dirname "$OUT")"
PARTIAL="$OUT.partial"
scratch="$(mktemp -d)"
trap 'rm -rf "$scratch" "$PARTIAL"' EXIT
rm -f "$OUT"

git -C "$ROOT" archive --format=zip --prefix="mindweave/" -o "$PARTIAL" "$REF"

size="$(wc -c < "$PARTIAL" | tr -d ' ')"
names="$(unzip -Z1 "$PARTIAL")"
fail=0

if (( size > LIMIT )); then
  echo "FAIL size: $size bytes > $LIMIT" >&2
  fail=1
fi

# Build output, run data, credentials and editor or OS litter must never be in the package.
bad="$(printf '%s\n' "$names" | grep -E '(^|/)(bin|obj|\.vs|\.idea|artifacts|TestResults)/|\.(db|db-wal|db-shm|sqlite|user|suo|pfx|p12|key)$|(^|/)\.DS_Store$|(^|/)\._|(^|/)\.env(\.|$)' || true)"
if [[ -n "$bad" ]]; then
  echo "FAIL unwanted files:" >&2
  printf '%s\n' "$bad" | sed 's/^/  /' >&2
  fail=1
fi

# The things a reader needs to build and run it.
for required in mindweave/Mindweave.slnx mindweave/global.json mindweave/nuget.config mindweave/src/Mindweave.Desktop/Mindweave.Desktop.csproj \
    mindweave/README.md mindweave/LICENSE mindweave/docs/requirements.md mindweave/docs/architecture.md mindweave/docs/design/run-guide.md; do
  # A here-string, not a pipe: grep -q stops at the first match, and under pipefail the writer's SIGPIPE would count as
  # "missing" once the list is longer than the pipe buffer.
  if ! grep -qx "$required" <<< "$names"; then
    echo "FAIL missing: $required" >&2
    fail=1
  fi
done

# The package presents the product as Mindweave alone: no development tooling or process records (kept out by
# export-ignore in .gitattributes) and no development-line or channel names in any packaged file.
process="$(printf '%s\n' "$names" | grep -E '^mindweave/(STATUS\.md|AGENTS\.md|CLAUDE\.md|\.github/|prototypes/|scripts/|docs/(reviews|history|ideas)/)' || true)"
if [[ -n "$process" ]]; then
  echo "FAIL development records in the package:" >&2
  printf '%s\n' "$process" | sed 's/^/  /' >&2
  fail=1
fi
unzip -q "$PARTIAL" -d "$scratch"
marked="$(grep -rIl -i -E 'claude[-]auto|codex[-]steady|codex [t]rack|track[/]|激进[轨]|稳健[轨]' "$scratch/mindweave" | sed "s|^$scratch/||" || true)"
if [[ -n "$marked" ]]; then
  echo "FAIL development-line names in packaged files:" >&2
  printf '%s\n' "$marked" | sed 's/^/  /' >&2
  fail=1
fi

# Relative links in packaged Markdown that point at files the package leaves out (reported once per file and target,
# not failed): the documents are the repository's own, and some of their links lead to material the package omits.
dead="$(cd "$scratch/mindweave" && find . -name '*.md' -print0 | xargs -0 perl -ne '
  while (/\]\(([^)#\s]+)(#[^)]*)?\)/g) {
    my $t = $1; next if $t =~ m{^[a-z]+:|^/};
    (my $dir = $ARGV) =~ s{[^/]*$}{};
    print "$ARGV -> $t\n" unless -e "$dir$t";
  }' | sed 's|^\./||' | sort -u || true)"
if [[ -n "$dead" ]]; then
  echo "note: links to files outside the package:"
  printf '%s\n' "$dead" | sed 's/^/  /'
fi

files="$(printf '%s\n' "$names" | grep -vc '/$')"
if (( fail == 0 )); then
  mv "$PARTIAL" "$OUT"
  echo "package: $OUT"
else
  echo "package: none (a check failed)"
fi
echo "commit:  $SHA"
printf 'size:    %s bytes (%s KB, limit 10 MB)\n' "$size" "$((size / 1024))"
echo "files:   $files"
echo "top-level contents (files per folder):"
printf '%s\n' "$names" | grep -v '/$' | awk -F/ '{ print (NF > 2 ? $2 "/" : $2) }' | sort | uniq -c | sort -rn | sed 's/^/  /'
exit "$fail"
