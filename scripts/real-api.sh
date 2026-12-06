#!/usr/bin/env bash
# Real AI service for development tests (macOS). Secrets never touch the repository, the command line or logs.
#
#   scripts/real-api.sh configure [profile]   enter address, model and key once (key goes to the login keychain)
#   scripts/real-api.sh test [profile] [name] run the opt-in real-service tests against that profile; with a name,
#                                             only the tests whose full name contains it (e.g. Workspace_names)
#   scripts/real-api.sh eval [profile] [ids]  run the agent evaluation (docs/design/agent-loop.md §4): 21 scenarios against
#                                             a fake web, with the prompts as built; optional comma-separated scenario ids;
#                                             writes a Markdown and a JSON report (MINDWEAVE_RUN_EVAL_REPORT names the file)
#   scripts/real-api.sh compare [profile] [ids]
#                                             the same with the previous prompts and the current ones, and a side-by-side
#                                             report (docs/design/reply-quality.md Q10): twice the requests of eval.
#                                             MINDWEAVE_RUN_EVAL_JUDGE=1 adds the judge's hints (about 55 more requests);
#                                             MINDWEAVE_RUN_EVAL_PRICES=in,out (per million tokens, here or in the profile
#                                             file) adds the cost; MINDWEAVE_RUN_EVAL_BUDGET=<USD> with prices stops
#                                             before a step that could pass that cost
#   scripts/real-api.sh list                  show configured profiles (never the key)
#   scripts/real-api.sh remove [profile]      delete a profile and its key
#
# The key is read by Apple's `security` tool from its own hidden prompt and stored as a generic password
# (service "Mindweave.claude-auto.dev", account = profile). Address and model live in
# ~/.config/mindweave-dev/claude-auto/<profile>.env. `test` passes the key only to the test process's environment.
# Real tests make a handful of short requests and may be billed by the provider.
set -euo pipefail

SERVICE="Mindweave.claude-auto.dev"
CONFIG_DIR="${XDG_CONFIG_HOME:-$HOME/.config}/mindweave-dev/claude-auto"
ROOT="$(git -C "$(dirname "$0")" rev-parse --show-toplevel)"
PROFILE="${2:-default}"

# The profile names a file and a keychain account (low finding repo-scripts-10): letters, digits, - and _ only, so it
# cannot reach outside the config folder.
[[ "$PROFILE" =~ ^[A-Za-z0-9_-]+$ ]] || { echo "Profile names use letters, digits, - and _ only." >&2; exit 1; }

if [[ "$(uname)" != "Darwin" ]]; then
  echo "real-api.sh uses the macOS keychain; run it on the Mac." >&2
  exit 1
fi

case "${1:-}" in
  configure)
    mkdir -p "$CONFIG_DIR"
    chmod 700 "$CONFIG_DIR"
    read -r -p "Base URL (OpenAI-compatible, e.g. https://api.deepseek.com or https://api.example.com/v1; Anthropic: https://api.anthropic.com/v1): " base
    read -r -p "Model ID: " model
    read -r -p "Protocol, chat_completions, messages or responses [chat_completions]: " protocol
    protocol="${protocol:-chat_completions}"
    [[ "$protocol" == chat_completions || "$protocol" == messages || "$protocol" == responses ]] || { echo "The protocol is chat_completions, messages or responses." >&2; exit 1; }
    # http only for this machine itself: http://localhost.example.com would otherwise pass a prefix match.
    [[ "$base" == https://* || "$base" =~ ^http://(localhost|127\.0\.0\.1)(:[0-9]+)?(/|$) ]] || { echo "Use an https:// address." >&2; exit 1; }
    [[ -n "$model" ]] || { echo "Model ID is required." >&2; exit 1; }
    echo "Now paste the API key at the keychain prompt (input is hidden; you may be asked twice):"
    # -w as the last option makes `security` prompt for the secret itself; -U updates an existing item.
    security add-generic-password -U -s "$SERVICE" -a "$PROFILE" -l "$SERVICE ($PROFILE)" -w
    umask 077
    printf 'MINDWEAVE_REAL_API_URL=%q\nMINDWEAVE_REAL_API_MODEL=%q\nMINDWEAVE_REAL_API_PROTOCOL=%q\n' "$base" "$model" "$protocol" > "$CONFIG_DIR/$PROFILE.env"
    echo "Saved profile '$PROFILE'. Run: scripts/real-api.sh test $PROFILE"
    ;;
  test)
    [[ -f "$CONFIG_DIR/$PROFILE.env" ]] || { echo "No profile '$PROFILE'. Run: scripts/real-api.sh configure $PROFILE" >&2; exit 1; }
    # shellcheck disable=SC1090
    source "$CONFIG_DIR/$PROFILE.env"
    # Evaluation prices may live in the profile file too; the test reads them from its environment.
    if [[ -n "${MINDWEAVE_RUN_EVAL_PRICES:-}" ]]; then export MINDWEAVE_RUN_EVAL_PRICES; fi
    key="$(security find-generic-password -s "$SERVICE" -a "$PROFILE" -w)" || { echo "Key for '$PROFILE' not found in the keychain." >&2; exit 1; }
    MINDWEAVE_REAL_API_URL="$MINDWEAVE_REAL_API_URL" MINDWEAVE_REAL_API_MODEL="$MINDWEAVE_REAL_API_MODEL" MINDWEAVE_REAL_API_KEY="$key" \
      MINDWEAVE_REAL_API_PROTOCOL="${MINDWEAVE_REAL_API_PROTOCOL:-chat_completions}" \
      dotnet test "$ROOT/tests/Mindweave.Infrastructure.Tests" --filter "Category=RealApi${3:+&FullyQualifiedName~$3}" --logger "console;verbosity=normal"
    ;;
  eval|compare)
    editions=current
    [[ "$1" == compare ]] && editions=previous,current
    report="${MINDWEAVE_RUN_EVAL_REPORT:-${TMPDIR:-/tmp}/mindweave-run-$1-$(date +%Y%m%d-%H%M%S)-$PROFILE.md}"
    MINDWEAVE_RUN_EVAL_REPORT="$report" MINDWEAVE_RUN_EVAL_ONLY="${3:-}" MINDWEAVE_RUN_EVAL_EDITIONS="$editions" "$0" test "$PROFILE" RunEval
    echo "Report: $report (and ${report%.md}.json)"
    ;;
  list)
    ls "$CONFIG_DIR" 2>/dev/null | sed -n 's/\.env$//p' || true
    ;;
  remove)
    security delete-generic-password -s "$SERVICE" -a "$PROFILE" >/dev/null 2>&1 || true
    rm -f "$CONFIG_DIR/$PROFILE.env"
    echo "Removed profile '$PROFILE'."
    ;;
  *) sed -n '2,23p' "$0"; exit 64 ;;
esac
