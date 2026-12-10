"""Shared helpers for the fact scripts: the product source files of a repository."""
import os

def source_files(root, exts=(".cs",)):
    out = []
    for base, dirs, files in os.walk(os.path.join(root, "src")):
        dirs[:] = [d for d in dirs if d not in ("bin", "obj")]
        for f in files:
            if f.endswith(exts):
                out.append(os.path.relpath(os.path.join(base, f), root))
    return sorted(out)
