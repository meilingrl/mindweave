#!/usr/bin/env bash
# Drives the Windows 11 test machine over SSH: the home network when it answers, else Tailscale. Key-based login only;
# never prompts for a password.
#
#   scripts/windows.sh sync      copy the current working tree (tracked + untracked, not ignored) to the machine
#   scripts/windows.sh test      sync, then run the full test suite there
#   scripts/windows.sh publish   sync, then publish a self-contained Mindweave.exe for interactive use
#   scripts/windows.sh exec CMD  run a PowerShell command inside the remote checkout
#
# Environment: MINDWEAVE_WIN_LAN_HOST (SSH alias for the direct home-network path, default win-lan; tried first,
# set it empty to skip), MINDWEAVE_WIN_HOST (default win-home), MINDWEAVE_WIN_DIR (default E:/mindweave-claude-auto),
# MINDWEAVE_WIN_SOCKS (default 127.0.0.1:7898), MINDWEAVE_WIN_APP (publish folder under that dir, default app),
# MINDWEAVE_WIN_CHANNEL (channel stamped by publish, default dev: a test build never opens a release build's data;
# set it to release for a build to demonstrate, or claude-auto-dev to reach test data made before 2026-11-16).
# Away from home, this Mac reaches the tailnet through a userspace Tailscale instance that exposes only a loopback
# SOCKS proxy, so SSH goes through it; set MINDWEAVE_WIN_SOCKS empty to connect directly.
set -euo pipefail

HOST="${MINDWEAVE_WIN_HOST:-win-home}"
DIR="${MINDWEAVE_WIN_DIR:-E:/mindweave-claude-auto}"
SRC="$DIR/src-snapshot"
APP="${MINDWEAVE_WIN_APP:-app}"
CHANNEL="${MINDWEAVE_WIN_CHANNEL:-dev}"
ROOT="$(git -C "$(dirname "$0")" rev-parse --show-toplevel)"
SOCKS="${MINDWEAVE_WIN_SOCKS-127.0.0.1:7898}"
LAN_HOST="${MINDWEAVE_WIN_LAN_HOST-win-lan}"
SSH_OPTS=(-o BatchMode=yes -o ConnectTimeout=20 -o ServerAliveInterval=15 -o ServerAliveCountMax=4)
# The direct home-network path is fast and does not drop long sessions; the relayed tailnet path does.
# The alias (in ~/.ssh/config, so no home address lives in the repo) is used whenever it answers quickly.
if [[ -n "$LAN_HOST" ]] && ssh -o BatchMode=yes -o ConnectTimeout=3 "$LAN_HOST" exit >/dev/null 2>&1; then
  HOST="$LAN_HOST"
  echo "using $HOST (home network)" >&2
elif [[ -n "$SOCKS" ]]; then
  SSH_OPTS+=(-o "ProxyCommand=nc -X 5 -x $SOCKS %h %p")
fi

# The tailnet path is relayed and occasionally drops connections; retry only connection-level
# failures (ssh exit 255; keep-alives turn a stalled link into one), never a command that ran and failed.
retry_ssh() {
  local attempt status
  for attempt in 1 2 3 4 5 6; do
    "$@" && return 0
    status=$?
    [[ $status -eq 255 ]] || return $status
    echo "connection failed (attempt $attempt), retrying..." >&2
    sleep 2
  done
  return 255
}

remote() {
  # Encoded so quoting survives cmd.exe and PowerShell unchanged.
  local script="\$ErrorActionPreference='Stop'; \$ProgressPreference='SilentlyContinue'; [Console]::OutputEncoding=[Text.Encoding]::UTF8; \$env:DOTNET_CLI_UI_LANGUAGE='en'; \$env:DOTNET_NOLOGO='1'; $1"
  local encoded
  encoded="$(printf '%s' "$script" | iconv -t UTF-16LE | base64 | tr -d '\n')"
  retry_ssh ssh "${SSH_OPTS[@]}" "$HOST" "powershell -NoProfile -NonInteractive -EncodedCommand $encoded"
}

sync() {
  retry_ssh sync_once
}

sync_once() {
  # Run on the left of && by retry_ssh, so errexit does not hold here: every step that can fail says so and returns
  # (low finding repo-scripts-7). Only a dropped connection returns 255, the one failure worth sending again.
  # Sources are replaced wholesale so deleted files do not linger; bin/ and obj/ are inside the snapshot and go too.
  # A transfer cut off mid-stream can leave its tar running and holding files; stop only those for this folder.
  remote "Get-CimInstance Win32_Process -Filter \"Name='tar.exe'\" | Where-Object { \$_.CommandLine -like '*$SRC*' } | ForEach-Object { Stop-Process -Id \$_.ProcessId -Force }; if (Test-Path '$SRC') { Remove-Item -Recurse -Force '$SRC' }; New-Item -ItemType Directory -Force '$SRC' | Out-Null" || {
    echo "could not clear $SRC on $HOST (a running test host or build node may hold a file there)" >&2
    return 1
  }
  # Working tree as it is now: tracked files that still exist plus untracked, non-ignored ones. Compressed
  # (about a quarter of the size) because the relayed tailnet link is slow and drops long transfers.
  local files expected actual sent
  files="$(cd "$ROOT" && git ls-files -z --cached --others --exclude-standard -- . ':!prototypes' ':!docs/reviews' \
    | perl -0ne 'chomp; print "$_\n" if -e $_')" || { echo "could not list the working tree" >&2; return 1; }
  expected="$(printf '%s\n' "$files" | wc -l | tr -d ' ')"
  (cd "$ROOT" && printf '%s\n' "$files" | tr '\n' '\0' \
    | COPYFILE_DISABLE=1 xargs -0 tar --no-xattrs --no-mac-metadata -czf -) \
    | ssh "${SSH_OPTS[@]}" "$HOST" "tar -xzf - -C $SRC" || {
    sent=("${PIPESTATUS[@]}")
    [[ ${sent[1]} -eq 255 ]] && return 255
    echo "the transfer failed: local tar exited ${sent[0]}, remote tar ${sent[1]}" >&2
    return 1
  }
  # A relay drop can end the stream early while the remote tar still exits 0 with a partial tree.
  actual="$(remote "(Get-ChildItem -Recurse -File -Force '$SRC' | Measure-Object).Count" | tr -d '\r')"
  if [[ "$actual" != "$expected" ]]; then
    echo "sync incomplete: $actual of $expected files arrived" >&2
    return 255
  fi
  echo "synced $(cd "$ROOT" && git rev-parse --short HEAD)$(cd "$ROOT" && git diff --quiet HEAD || echo '+dirty') to $HOST:$SRC"
}

case "${1:-}" in
  sync) sync ;;
  test)
    sync
    # stderr is merged inside cmd: under ErrorActionPreference=Stop, PowerShell would turn the first stderr
    # line from dotnet into a terminating error and cut the run short. The full log stays on the machine.
    remote "Set-Location '$SRC'; dotnet --version; cmd /c 'dotnet test Mindweave.slnx -c Release 2>&1' | Tee-Object -FilePath '$DIR/test.log' | Select-String -Pattern 'error|warn|\[FAIL\]|Passed!|Failed!|Exception|Assert'; exit \$LASTEXITCODE"
    ;;
  publish)
    sync
    # The synced copy has no .git, so the commit is passed in, as daily.sh does, for the version line in Settings. The
    # folder is emptied first: a file an earlier build left there would otherwise ship with this one (ci-build-10).
    commit="$(git -C "$ROOT" rev-parse HEAD)"
    date="$(git -C "$ROOT" log -1 --format=%cs HEAD)"
    remote "Set-Location '$SRC'; if (Test-Path '$DIR/$APP') { Remove-Item -Recurse -Force '$DIR/$APP' }; cmd /c 'dotnet publish src/Mindweave.Desktop -c Release -r win-x64 --self-contained -p:MindweaveChannel=$CHANNEL -p:SourceRevisionId=$commit -p:MindweaveCommitDate=$date -o $DIR/$APP 2>&1' | Select-String -Pattern 'error|warn|->'; if (\$LASTEXITCODE -ne 0) { exit \$LASTEXITCODE }; 'bundles the .NET runtime ' + ((Get-Content -Raw '$DIR/$APP/Mindweave.runtimeconfig.json' | ConvertFrom-Json).runtimeOptions.includedFrameworks | Where-Object name -eq 'Microsoft.NETCore.App').version"
    echo "run on Windows: $DIR/$APP/Mindweave.exe (channel $CHANNEL)"
    ;;
  exec) shift; remote "Set-Location '$SRC'; $*" ;;
  *) sed -n '2,14p' "$0"; exit 64 ;;
esac
