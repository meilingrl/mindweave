#!/usr/bin/env python3
"""Compares the cases of a performance run with the baseline of this machine (D-051, docs/design/testing.md).

  perf-baseline.py machine                          prints this machine's key
  perf-baseline.py compare RESULTS...               compares with tests/perf-baselines/<machine>.json; several
                                                    result files (runs) are merged case by case, the fastest kept
  perf-baseline.py record --reason TEXT RESULTS...  writes the measured times as this machine's baseline

RESULTS are the files PerfCase writes (MINDWEAVE_PERF_RESULTS): one JSON object per line with "case", "ms" and
"moment". A case is flagged when it is more than 25% and more than 2 ms slower than its baseline. compare exits 2 when
a case is flagged; 3 when none is but a case was not compared (a baseline case not measured, because its test failed
before measuring it or it was renamed or dropped, or a measured case with no entry); 0 otherwise, also when this machine
has no baseline (then only the perceptible classes, which the tests check themselves, apply: so on the hosted CI
runners, whose hardware changes from run to run).
With GITHUB_STEP_SUMMARY set, the table and the merged results go there too.
"""
import json
import os
import platform
import re
import subprocess
import sys
from datetime import date
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
BASELINES = ROOT / "tests" / "perf-baselines"
SLOWER = 1.25
FLOOR_MS = 2.0


def cpu_name():
    system = platform.system()
    try:
        if system == "Darwin":
            return subprocess.run(["sysctl", "-n", "machdep.cpu.brand_string"], capture_output=True, text=True, check=True).stdout.strip()
        if system == "Linux":
            for line in Path("/proc/cpuinfo").read_text(encoding="utf-8").splitlines():
                if line.lower().startswith("model name"):
                    return line.split(":", 1)[1].strip()
    except (OSError, subprocess.CalledProcessError):
        pass
    return platform.processor() or "unknown"


def machine():
    """The OS, the architecture, the processor and its count: a baseline holds only for the hardware it was measured on."""
    explicit = os.environ.get("MINDWEAVE_PERF_MACHINE")
    if explicit:
        return explicit
    raw = f"{platform.system()}-{platform.machine()}-{cpu_name()}-{os.cpu_count()}"
    return re.sub(r"[^a-z0-9]+", "-", raw.lower()).strip("-")


def read_results(paths):
    merged = {}
    for path in paths:
        p = Path(path)
        if not p.exists():
            continue
        for line in p.read_text(encoding="utf-8").splitlines():
            if not line.strip():
                continue
            item = json.loads(line)
            name = item["case"]
            if name not in merged or item["ms"] < merged[name]["ms"]:
                merged[name] = {"ms": item["ms"], "moment": item["moment"]}
    return merged


def baseline_path():
    return BASELINES / f"{machine()}.json"


def compare(paths):
    measured = read_results(paths)
    path = baseline_path()
    base = json.loads(path.read_text(encoding="utf-8"))["cases"] if path.exists() else None
    rows, flagged = [], []
    for name in sorted(measured):
        ms = measured[name]["ms"]
        was = base.get(name, {}).get("ms") if base else None
        if was is None:
            rows.append((name, measured[name]["moment"], "", f"{ms:.1f}", "", "NO BASELINE" if base else "new"))
            continue
        ratio = ms / was if was > 0 else 1.0
        slow = ms > was * SLOWER and ms - was > FLOOR_MS
        if slow:
            flagged.append(name)
        rows.append((name, measured[name]["moment"], f"{was:.1f}", f"{ms:.1f}", f"{ratio:.2f}", "SLOWER" if slow else ""))
    missing = sorted(set(base or {}) - set(measured))
    unrecorded = sorted(set(measured) - set(base)) if base else []

    lines = [f"Performance cases on {machine()}" + ("" if base else " (no baseline for this machine: classes only)"), ""]
    lines.append("| case | moment | baseline ms | measured ms | ratio | |")
    lines.append("| --- | --- | ---: | ---: | ---: | --- |")
    lines += [f"| {' | '.join(r)} |" for r in rows]
    if missing:
        lines += ["", "In the baseline but not measured this run: " + ", ".join(missing)]
    if unrecorded:
        lines += ["", "Measured but not in the baseline: " + ", ".join(unrecorded)]
    if missing or unrecorded:
        lines += ["", "A case not compared fails the run. A baseline case is not measured when its test failed "
                  "before measuring it (see the failed test) or when it was renamed or dropped. A renamed, new or "
                  f"dropped case needs its entry in {path.relative_to(ROOT)} changed by hand, from a quiet run of its "
                  "own test: recording the baseline again (scripts/perf.sh record \"REASON\") takes every case from "
                  "one run, and with it any slowdown under 25%."]
    if flagged:
        lines += ["", f"Slower than the baseline by more than {round((SLOWER - 1) * 100)}%: " + ", ".join(flagged)]
    text = "\n".join(lines)
    print(text)
    summary = os.environ.get("GITHUB_STEP_SUMMARY")
    if summary:
        with open(summary, "a", encoding="utf-8") as out:
            out.write(text + "\n\n<details><summary>Results</summary>\n\n```\n")
            for name in sorted(measured):
                out.write(json.dumps({"case": name, "ms": measured[name]["ms"], "moment": measured[name]["moment"]}, ensure_ascii=False) + "\n")
            out.write("```\n</details>\n")
    return 2 if flagged else 3 if missing or unrecorded else 0


def record(reason, paths):
    measured = read_results(paths)
    if not measured:
        print("perf-baseline: no results to record", file=sys.stderr)
        return 1
    path = baseline_path()
    old = json.loads(path.read_text(encoding="utf-8")) if path.exists() else {"cases": {}}
    cases = {}
    for name in sorted(measured):
        entry = {"ms": measured[name]["ms"], "moment": measured[name]["moment"]}
        was = old["cases"].get(name)
        if was is not None and measured[name]["ms"] > was["ms"] * SLOWER and measured[name]["ms"] - was["ms"] > FLOOR_MS:
            entry["accepted"] = f"{date.today().isoformat()}, was {was['ms']} ms: {reason}"
        elif was is not None and "accepted" in was:
            entry["accepted"] = was["accepted"]
        cases[name] = entry
    BASELINES.mkdir(parents=True, exist_ok=True)
    document = {"machine": machine(), "recorded": date.today().isoformat(), "reason": reason, "cases": cases}
    path.write_text(json.dumps(document, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(f"Recorded {len(cases)} cases in {path.relative_to(ROOT)}")
    return 0


def whole_output():
    """Makes every print arrive whole, whatever the system's code page.

    Windows gives a Python whose output is redirected the ANSI code page (cp1252 on CI), and a case name with Chinese
    in it then raised UnicodeEncodeError before the comparison was printed. Redirected output is written as UTF-8, as
    test-shards.py and test-timings.py write it; a console keeps its own encoding, and a character it cannot show is
    written as an escape and never raises.
    """
    for stream in (sys.stdout, sys.stderr):
        if stream.isatty():
            stream.reconfigure(errors="backslashreplace")
        else:
            stream.reconfigure(encoding="utf-8", errors="backslashreplace")


def main(argv):
    whole_output()
    if len(argv) >= 1 and argv[0] == "machine":
        print(machine())
        return 0
    if len(argv) >= 2 and argv[0] == "compare":
        return compare(argv[1:])
    if len(argv) >= 4 and argv[0] == "record" and argv[1] == "--reason" and argv[2].strip():
        return record(argv[2], argv[3:])
    print(__doc__, file=sys.stderr)
    return 1


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
