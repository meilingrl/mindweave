#!/usr/bin/env bash
# The performance cases (D-051; docs/design/testing.md "Performance"), at full size in Release.
#
#   scripts/perf.sh                   measures every case and compares it with this machine's baseline
#   scripts/perf.sh record "REASON"   measures every case and writes the times as this machine's baseline
#
# Each case checks its perceptible class itself (about 0.1 s for a direct reaction, about 1 s for opening something;
# longer work shows progress) and writes its time to a results file. scripts/perf-baseline.py then compares the times
# with tests/perf-baselines/<machine>.json and flags a case more than 25% slower. A flagged run is measured once more
# and each case keeps its faster time, so one slow moment of a shared machine is not a slowdown.
# The cases run one at a time: run beside each other they slowed each other down by up to 2.5 times (health check M-1).
#
# Storage: about 1,000 conversations and a 200-turn conversation with 20,000-character answers, generated in a
# temporary directory (tests/Mindweave.Infrastructure.Tests/Performance). Rendering: answers of about 30,000 and
# 100,000 characters of Markdown and a 60-turn conversation in the headless window with real text layout
# (tests/Mindweave.Desktop.Tests/Performance), and the network's layouts of 1,000 dots.
set -euo pipefail

ROOT="$(git -C "$(dirname "$0")" rev-parse --show-toplevel)"
PY="$(command -v python3 || command -v python)" || { echo "perf: python3 (or python) is needed" >&2; exit 1; }
MODE="${1:-check}"
if [[ "$MODE" == record && -z "${2:-}" ]]; then
  echo "perf: record needs the reason a slower time is accepted (or that this is a first baseline)" >&2
  exit 1
fi

WORK="$(mktemp -d)"
trap 'rm -rf "$WORK"' EXIT

# One run of every case into $1; fails when a case is past its class or a test fails.
# DOTNET_TC_CallCountingDelayMs=0: the runtime optimizes a method after 30 calls at once, instead of waiting until no new
# code has been compiled for 100 ms. A case that keeps compiling new code (opening a page builds new views) otherwise
# measures unoptimized code, unless a test that ran before it in the same process, in xUnit's random order, happened to
# use the same code: the workspace cases took 1.5 to 3 times longer in one run than in the next (perf-wide-20261213).
measure() {
  local results="$1" failed=0 project
  : > "$results"
  for project in Mindweave.Infrastructure.Tests Mindweave.Desktop.Tests; do
    DOTNET_TC_CallCountingDelayMs=0 MINDWEAVE_PERF=1 MINDWEAVE_PERF_RESULTS="$results" dotnet test "$ROOT/tests/$project" -c Release \
      --filter "Category=Performance" --logger "console;verbosity=detailed" \
      -- xUnit.ParallelizeTestCollections=false xUnit.MaxParallelThreads=1 || failed=1
  done
  return "$failed"
}

status=0
measure "$WORK/1.jsonl" || status=1

if [[ "$MODE" == record ]]; then
  "$PY" -I "$ROOT/scripts/perf-baseline.py" record --reason "$2" "$WORK/1.jsonl"
  exit "$status"
fi

compared=0
GITHUB_STEP_SUMMARY= "$PY" -I "$ROOT/scripts/perf-baseline.py" compare "$WORK/1.jsonl" > /dev/null || compared=$?
if ((compared == 2)); then
  echo "perf: a case is slower than the baseline; measuring once more"
  measure "$WORK/2.jsonl" || status=1
fi

compared=0
"$PY" -I "$ROOT/scripts/perf-baseline.py" compare "$WORK"/*.jsonl || compared=$?
((compared == 0)) || status=1
exit "$status"
