"""hotspots.csv: per source file, its size and how often it changed and was fixed since 2026-11-01."""
import collections, csv, os, subprocess, sys
from common import source_files
root = sys.argv[1]; here = os.path.dirname(os.path.abspath(__file__)); SINCE = "2026-11-01"
def git(*a): return subprocess.run(["git", "-C", root, *a], capture_output=True, text=True, check=True).stdout
commits = collections.Counter(); fixes = collections.Counter(); tasks = collections.Counter()
for block in git("log", "--no-merges", "--since", SINCE, "--name-only", "--format=%x01%s", "--", "src").split("\x01")[1:]:
    lines = block.strip().split("\n"); is_fix = "fix" in lines[0].lower()
    for f in filter(None, lines[1:]):
        commits[f] += 1; fixes[f] += is_fix
for m in git("log", "--first-parent", "--merges", "--since", SINCE, "--format=%H").split():
    for f in filter(None, git("diff", "--name-only", m + "^1", m, "--", "src").split("\n")):
        tasks[f] += 1
rows = []
for f in source_files(root, (".cs", ".axaml")):
    n = sum(1 for _ in open(os.path.join(root, f), encoding="utf-8", errors="replace"))
    rows.append((f, n, commits[f], fixes[f], tasks[f]))
rows.sort(key=lambda r: -(r[1] * r[2]))
with open(os.path.join(here, "hotspots.csv"), "w", newline="") as o:
    w = csv.writer(o); w.writerow(["path", "lines", "commits", "fix_commits", "tasks"]); w.writerows(rows)
