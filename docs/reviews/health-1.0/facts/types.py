"""types.csv: large types and types with many constructor parameters, as a rough sign of too many jobs."""
import csv, os, re, sys
from common import source_files
root = sys.argv[1]; here = os.path.dirname(os.path.abspath(__file__))
DECL = re.compile(r"^(\s*)(?:(?:public|internal|private|protected|sealed|static|abstract|partial|readonly|file)\s+)*(?:class|record(?:\s+struct|\s+class)?|struct)\s+([A-Z]\w+)\s*(?:<[^>]*>)?\s*(\(([^)]*)\))?", re.M | re.S)
def params(s): return 0 if not s or not s.strip() else len(re.split(r",(?![^<>]*>)", s))
rows = {}
for f in source_files(root):
    t = open(os.path.join(root, f), encoding="utf-8", errors="replace").read()
    for m in DECL.finditer(t):
        name = m.group(2); start = t.find("{", m.end()); semi = t.find(";", m.end())
        if start == -1 or (semi != -1 and semi < start): continue
        depth = 0; i = start
        while i < len(t):
            c = t[i]
            if c == "{": depth += 1
            elif c == "}":
                depth -= 1
                if depth == 0: break
            i += 1
        body = t[start:i]; lines = body.count("\n") + 1
        public = len(re.findall(r"^\s+public\s", body, re.M))
        ctor = max([params(m.group(4))] + [params(p) for p in re.findall(r"\b(?:public|internal|private|protected)\s+" + name + r"\s*\(([^)]*)\)", body, re.S)])
        key = (name, f) if "partial" not in m.group(0) else (name, os.path.dirname(f) + "/(partial)")
        old = rows.get(key, (0, 0, 0)); rows[key] = (old[0] + lines, old[1] + public, max(old[2], ctor))
out = [(n, p, *v) for (n, p), v in rows.items() if v[0] > 300 or v[2] > 8]
out.sort(key=lambda r: -r[2])
with open(os.path.join(here, "types.csv"), "w", newline="") as o:
    w = csv.writer(o); w.writerow(["type", "path", "lines", "public_members", "constructor_parameters"]); w.writerows(out)
