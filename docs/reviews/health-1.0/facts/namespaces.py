"""namespace-deps.csv, cycles.txt, fan-in.csv: who depends on whom inside the solution."""
import collections, csv, os, re, sys
from common import source_files
root = sys.argv[1]; here = os.path.dirname(os.path.abspath(__file__))
NS = re.compile(r"^\s*namespace\s+([\w.]+)", re.M); USING = re.compile(r"^\s*(?:global\s+)?using\s+(?:static\s+)?(Mindweave[\w.]*)\s*;", re.M)
FULL = re.compile(r"\b(Mindweave(?:\.[A-Z]\w*)+)\.[A-Z]\w*"); DECL = re.compile(r"\b(?:class|record|struct|interface|enum)\s+([A-Z]\w+)")
text = {f: open(os.path.join(root, f), encoding="utf-8", errors="replace").read() for f in source_files(root)}
ns_of = {f: (NS.search(t).group(1) if NS.search(t) else "") for f, t in text.items()}
known = set(ns_of.values()) - {""}
edges = collections.defaultdict(set)
for f, t in text.items():
    a = ns_of[f]
    if not a: continue
    used = set(USING.findall(t)) | set(FULL.findall(t))
    for b in used:
        while b and b not in known: b = b.rpartition(".")[0]
        if b and b != a: edges[(a, b)].add(f)
with open(os.path.join(here, "namespace-deps.csv"), "w", newline="") as o:
    w = csv.writer(o); w.writerow(["from", "to", "files"])
    for (a, b), fs in sorted(edges.items(), key=lambda e: (e[0][0], -len(e[1]))): w.writerow([a, b, len(fs)])
graph = collections.defaultdict(set)
for a, b in edges: graph[a].add(b)
# Strongly connected components (Tarjan): each one with more than one namespace is a knot of cycles.
index = {}; low = {}; stack = []; on = set(); sccs = []; counter = [0]
sys.setrecursionlimit(10000)
def visit(v):
    index[v] = low[v] = counter[0]; counter[0] += 1; stack.append(v); on.add(v)
    for w_ in graph[v]:
        if w_ not in index: visit(w_); low[v] = min(low[v], low[w_])
        elif w_ in on: low[v] = min(low[v], index[w_])
    if low[v] == index[v]:
        comp = []
        while True:
            x = stack.pop(); on.discard(x); comp.append(x)
            if x == v: break
        if len(comp) > 1: sccs.append(sorted(comp))
for v in sorted(known):
    if v not in index: visit(v)
with open(os.path.join(here, "cycles.txt"), "w") as o:
    o.write("Groups of namespaces that depend on each other in a circle, then every pair that depends both ways.\n\n")
    for c in sorted(sccs, key=len, reverse=True): o.write(f"group of {len(c)}: " + ", ".join(c) + "\n")
    o.write("\n")
    for (a, b) in sorted(edges):
        if a < b and (b, a) in edges: o.write(f"pair: {a} ({len(edges[(a,b)])} files) <-> {b} ({len(edges[(b,a)])} files)\n")
words = {f: set(re.findall(r"[A-Z]\w+", t)) for f, t in text.items()}
decl = collections.defaultdict(set)
for f, t in text.items():
    for name in DECL.findall(t): decl[name].add(f)
# Short or repeated names (Text, Kind, None) match by accident, so only names of six letters or more declared in one file count.
fan = [(name, sum(1 for f, ws in words.items() if name in ws and f not in fs), sorted(fs)[0]) for name, fs in decl.items() if len(name) >= 6 and len(fs) == 1]
fan.sort(key=lambda r: -r[1])
with open(os.path.join(here, "fan-in.csv"), "w", newline="") as o:
    w = csv.writer(o); w.writerow(["type", "referencing_files", "declared_in"]); w.writerows(fan[:50])
