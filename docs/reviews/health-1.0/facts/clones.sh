#!/bin/sh
# clones.md: duplicated blocks in the product source (jscpd, run through npx; nothing is added to the product).
# Two passes: blocks of 12 lines or more, then a finer pass at 6 lines, each with its list of places.
set -e
root="$1"; here="$(cd "$(dirname "$0")" && pwd)"
cd "$root"
: > "$here/clones.md"
for pass in "12 100" "6 50"; do
  set -- $pass
  npx --yes jscpd@4 src --format csharp --min-lines "$1" --min-tokens "$2" \
    --ignore "**/bin/**,**/obj/**,**/Migrations/**" --reporters json --output "$here/jscpd-out" --silent
  python3 - "$here/jscpd-out/jscpd-report.json" "$1" "$2" >> "$here/clones.md" <<'PY'
import json, sys
r = json.load(open(sys.argv[1])); t = r["statistics"]["total"]
print(f"## Blocks of at least {sys.argv[2]} lines and {sys.argv[3]} tokens\n")
print(f"{t['clones']} clones, {t['duplicatedLines']} duplicated lines of {t['lines']} ({t['percentage']}%).\n")
print("| Lines | First place | Second place |\n| --- | --- | --- |")
for d in sorted(r["duplicates"], key=lambda d: -d["lines"]):
    a, b = d["firstFile"], d["secondFile"]
    print(f"| {d['lines']} | `{a['name']}:{a['start']}` | `{b['name']}:{b['start']}` |")
print()
PY
done
rm -rf "$here/jscpd-out"
