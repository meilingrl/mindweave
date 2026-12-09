#!/usr/bin/env bash
# The daily-use build of Mindweave on this Mac, kept apart from development (macOS only).
#
#   scripts/daily.sh publish [REF] [--accept-upgrade]  build REF (default main) as the new daily build
#   scripts/daily.sh trial [REF|current] [--with-backups] [--own-keys] [--rebuild]
#                                                      run a build on a copy of the daily data; the real data is untouched;
#                                                      a build of the same commit is reused unless --rebuild is given;
#                                                      --with-backups copies the app's own backups and replaced data too;
#                                                      --own-keys builds it on a channel of its own, so it cannot reach the
#                                                      daily keychain entries (saved keys then do not work in it)
#   scripts/daily.sh run                               start the current daily build
#   scripts/daily.sh rollback                          switch back to the previous daily build
#   scripts/daily.sh app                               (re)install ~/Applications/Mindweave.app from the current build
#   scripts/daily.sh backup                            copy the daily database to the backup folder
#   scripts/daily.sh status                            builds, data schema, latest backups
#   scripts/daily.sh signing                           create, once, the local certificate the daily builds are signed with
#
# Launch it from ~/Applications/Mindweave.app (Dock, Launchpad, Spotlight). That bundle stays at one path for good:
# publish and rollback replace only its Contents folder, so a Dock icon pinned to it keeps working across updates.
# Never pin anything inside Mindweave-daily/: the Dock resolves symlinks when you pin, so an icon dragged from
# current/ stays tied to one dated release, which a later publish deletes.
#
# The daily data is ~/Library/Application Support/Mindweave/claude-auto (channel "claude-auto", keychain service
# "Mindweave.claude-auto"). Every other build defaults to channel "dev", or "release" for Release builds
# (Directory.Build.props), so dev runs, tests and agent previews never open or migrate it. Only this script stamps the daily channel.
#
# publish only takes commits already merged into main, refuses while the daily app is open, copies the
# database to the backup folder first, keeps the previous build for rollback and records commit and schema version.
# A build with a newer schema upgrades the data on first launch (the app makes a verified backup before migrating);
# publish refuses it unless --accept-upgrade is given, which you should only pass after `trial` looked right.
#
# Environment: MINDWEAVE_DAILY_HOME (builds; default ~/Applications/Mindweave-daily),
# MINDWEAVE_DAILY_APP (the launcher bundle; default ~/Applications/Mindweave.app),
# MINDWEAVE_DAILY_BACKUP_DIR (database copies and attachment originals; default ~/Documents/Mindweave-daily-backups; best on another drive),
# MINDWEAVE_DAILY_DATA (daily data directory; for testing this script only),
# MINDWEAVE_TRIAL_APP (where a trial build is installed; default ~/Applications/Mindweave Trial.app),
# MINDWEAVE_TRIAL_DATA (the data copy a trial build runs on; default ~/Library/Caches/Mindweave Trial/data),
# MINDWEAVE_SIGNING_KEYCHAIN (the keychain holding the signing certificate; default the login keychain; for testing only).
#
# Signing (D-057): macOS ties permissions such as Accessibility to an application's signature. publish, app, rollback
# and trial sign the bundle with one self-signed certificate that `signing` creates, so a permission given once lasts
# across builds. Without that certificate the bundle stays as the build made it, and macOS may ask again after a publish.
set -euo pipefail

CHANNEL="claude-auto"
# A channel of its own for `trial --own-keys`: what the trial does to keys never reaches the daily keychain entries.
TRIAL_CHANNEL="daily-trial"
# The bundle id of a trial build: its permissions (Accessibility) are its own, never the daily app's.
TRIAL_BUNDLE_ID="local.mindweave.trial"
# Where a trial build is installed: one fixed place, so System Settings lists it and its permissions stay with one entry.
TRIAL_APP="${MINDWEAVE_TRIAL_APP:-$HOME/Applications/Mindweave Trial.app}"
# The data copy a trial build runs on: one fixed place, written into the bundle (LSEnvironment), so the trial runs on the copy
# however it is opened. macOS reopens an application itself after some permissions (Screen Recording: "Quit & Reopen"),
# without the environment this script passes; without this it would open the daily data.
TRIAL_DATA="${MINDWEAVE_TRIAL_DATA:-$HOME/Library/Caches/Mindweave Trial/data}"
MAINLINE="main"
ROOT="$(git -C "$(dirname "$0")" rev-parse --show-toplevel)"
APP_HOME="${MINDWEAVE_DAILY_HOME:-$HOME/Applications/Mindweave-daily}"
APP_BUNDLE="${MINDWEAVE_DAILY_APP:-$HOME/Applications/Mindweave.app}"
# Stable identity for Launch Services and the Dock; never change it, or pinned icons and settings tied to it go stale.
BUNDLE_ID="local.mindweave.daily"
LSREGISTER="/System/Library/Frameworks/CoreServices.framework/Frameworks/LaunchServices.framework/Support/lsregister"
BACKUP_DIR="${MINDWEAVE_DAILY_BACKUP_DIR:-$HOME/Documents/Mindweave-daily-backups}"
DATA="${MINDWEAVE_DAILY_DATA:-$HOME/Library/Application Support/Mindweave/$CHANNEL}"
DB="$DATA/mindweave.db"
SIGNING_NAME="Mindweave Local Signing"
SIGNING_KEYCHAIN="${MINDWEAVE_SIGNING_KEYCHAIN:-$HOME/Library/Keychains/login.keychain-db}"
KEEP_RELEASES=3
KEEP_BACKUPS=60

die() { echo "daily: $*" >&2; exit 1; }
note() { echo "daily: $*"; }

[[ "$(uname -s)" == "Darwin" ]] || die "macOS only"
case "$(uname -m)" in
  arm64) RID="osx-arm64" ;;
  x86_64) RID="osx-x64" ;;
  *) die "unsupported CPU $(uname -m)" ;;
esac

# Schema version a commit's build writes: migrations are declared 1..n in SchemaMigrations.cs. Refuses to guess
# when the declarations do not read as a gap-free 1..n list.
schema_of_ref() {
  local versions expected=1 v
  versions="$(git -C "$ROOT" show "$1:src/Mindweave.Infrastructure/Sqlite/Migrations/SchemaMigrations.cs" \
    | sed -nE 's/^[[:space:]]+(Migration\.Sql|new)\(([0-9]+), ".*/\2/p')"
  for v in $versions; do
    [[ "$v" == "$expected" ]] || die "cannot read the schema version of $1 (found migration $v where $expected was expected)"
    expected=$((expected + 1))
  done
  (( expected > 1 )) || die "cannot read the schema version of $1 (no migrations found)"
  echo $((expected - 1))
}

data_schema() {
  if [[ -f "$DB" ]]; then sqlite3 "$DB" 'PRAGMA user_version;'; else echo 0; fi
}

release_field() { sed -n "s/^$2=//p" "$1/release.txt" 2>/dev/null; }

# The app holds instance.lock open for as long as it runs (dotnet run of an old daily-channel build included).
app_running() { [[ -n "$(lsof -t "$DATA/instance.lock" 2>/dev/null || true)" ]]; }

require_closed() {
  if app_running; then die "the daily Mindweave is open; close it first"; fi
}

same_volume_warning() {
  local a b
  a="$(df -P "$DATA" 2>/dev/null | awk 'NR==2 {print $1}')"
  b="$(df -P "$BACKUP_DIR" 2>/dev/null | awk 'NR==2 {print $1}')"
  if [[ -n "$a" && "$a" == "$b" ]]; then
    note "note: backups are on the same disk as the data; set MINDWEAVE_DAILY_BACKUP_DIR to another drive to survive a disk failure"
  fi
}

# Consistent copy through SQLite's backup API (safe while the app is open), checked before it counts.
backup_db() {
  local reason="$1" dest
  [[ -f "$DB" ]] || { note "no daily database yet; nothing to back up"; return 0; }
  mkdir -p "$BACKUP_DIR"
  dest="$BACKUP_DIR/mindweave-v$(data_schema)-$(date -u +%Y%m%dT%H%M%SZ)-$reason.db"
  sqlite3 "$DB" ".backup '$dest'"
  [[ "$(sqlite3 "$dest" 'PRAGMA quick_check;')" == "ok" ]] || { rm -f "$dest"; die "backup failed its integrity check; nothing changed"; }
  note "backed up: $dest"
  # The attachment originals live beside the database, not in it (health check P1-1). They are named by their content and
  # never change, so one shared folder gathers them across copies; a database put back by hand finds its originals there.
  if [[ -d "$DATA/resources" ]]; then
    rsync -a --exclude /tmp/ "$DATA/resources/" "$BACKUP_DIR/resources/"
    note "attachment originals copied to: $BACKUP_DIR/resources"
  fi
  ls -1t "$BACKUP_DIR"/mindweave-v*.db 2>/dev/null | tail -n +$((KEEP_BACKUPS + 1)) | while IFS= read -r old; do rm -f "$old"; done
  same_volume_warning
}

# Publishes an exact commit (git archive, so no uncommitted or untracked files) stamped with the daily channel, and
# with MindweaveScriptKeepsCopies, so the Erase all data dialog names the copies this script keeps.
build_release() {
  local sha="$1" out="$2" channel="${3:-$CHANNEL}" src
  # Physical path: /var and /tmp are symlinks on macOS, and the build mixes both spellings otherwise.
  src="$(cd "$(mktemp -d "${TMPDIR:-/tmp}/mindweave-daily-src.XXXXXX")" && pwd -P)"
  git -C "$ROOT" archive "$sha" | tar -x -C "$src"
  note "building $(git -C "$ROOT" log -1 --format='%h %s' "$sha") for $RID ..."
  if ! dotnet publish "$src/src/Mindweave.Desktop" -c Release -r "$RID" --self-contained \
      -p:MindweaveChannel="$channel" -p:MindweaveScriptKeepsCopies=true -p:SourceRevisionId="$(git -C "$ROOT" rev-parse "$sha")" \
      -p:MindweaveCommitDate="$(git -C "$ROOT" log -1 --format=%cs "$sha")" -o "$out" -nologo -v quiet >"$src/publish.log" 2>&1; then
    tail -30 "$src/publish.log" >&2
    die "build failed (log: $src/publish.log)"
  fi
  rm -rf "$src"
  # The channel decides which data and keychain entries the build opens; check it really is the daily one.
  # The attribute blob is the length-prefixed key then the length-prefixed value, so this matches the exact value.
  CHANNEL_STAMP="$channel" perl -0777 -ne 'my $c = $ENV{CHANNEL_STAMP}; exit(/MindweaveChannel\Q@{[chr(length $c)]}$c\E(?!-)/ ? 0 : 1)' "$out/Mindweave.dll" \
    || die "build is not stamped with channel $channel; refusing"
  # A self-contained build carries the .NET runtime of the SDK that built it, and Windows Update never patches it
  # (dependencies-3): say which one, and keep it with the build.
  local runtime
  runtime="$(perl -0777 -ne 'print $1 if /"Microsoft\.NETCore\.App",\s*"version":\s*"([^"]+)"/' "$out/Mindweave.runtimeconfig.json" 2>/dev/null || true)"
  note "bundles the .NET runtime ${runtime:-(unknown)}"
  {
    echo "commit=$(git -C "$ROOT" rev-parse "$sha")"
    echo "subject=$(git -C "$ROOT" log -1 --format=%s "$sha")"
    echo "schema=$(schema_of_ref "$sha")"
    echo "built=$(date '+%Y-%m-%d %H:%M:%S %z')"
    echo "rid=$RID"
    echo "channel=$channel"
    echo "runtime=${runtime:-unknown}"
  } >"$out/release.txt"
}

# The Info.plist of a launcher bundle: bundle id, name shown, version, build version, commit, icon key (or empty).
# A value as XML text: &, < and > escaped.
xml_text() { local v="${1//&/&amp;}"; v="${v//</&lt;}"; printf '%s' "${v//>/&gt;}"; }

info_plist() {
  cat <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>CFBundleName</key><string>$2</string>
  <key>CFBundleDisplayName</key><string>$2</string>
  <key>CFBundleIdentifier</key><string>$1</string>
  <key>CFBundleExecutable</key><string>Mindweave</string>
  $6
  <key>CFBundlePackageType</key><string>APPL</string>
  <key>CFBundleInfoDictionaryVersion</key><string>6.0</string>
  <key>CFBundleShortVersionString</key><string>$3</string>
  <key>CFBundleVersion</key><string>$4</string>
  <key>MindweaveCommit</key><string>$5</string>
  <key>LSMinimumSystemVersion</key><string>12.0</string>
  <key>LSApplicationCategoryType</key><string>public.app-category.productivity</string>
  <key>NSHighResolutionCapable</key><true/>
  <key>NSPrincipalClass</key><string>NSApplication</string>
</dict>
</plist>
PLIST
}

# Installs a release into the launcher bundle. The bundle folder itself is never replaced (the Dock's bookmark
# points at it); only Contents is swapped, by rename, so the bundle is never half old and half new. The copy is an
# APFS clone where possible, so it costs no extra disk space next to the release folder.
install_bundle() {
  local rel="$1" contents staging old
  [[ -x "$rel/Mindweave" && -f "$rel/release.txt" ]] || die "not a daily release: $rel"
  contents="$APP_BUNDLE/Contents"
  staging="$APP_BUNDLE/Contents.new"
  old="$APP_BUNDLE/Contents.old"
  mkdir -p "$APP_BUNDLE"
  # Finish or undo a swap an earlier run left half done.
  if [[ ! -d "$contents" && -d "$old" ]]; then mv "$old" "$contents"; fi
  rm -rf "$staging" "$old"

  mkdir -p "$staging/MacOS" "$staging/Resources"
  cp -cR "$rel/." "$staging/MacOS/" 2>/dev/null || cp -R "$rel/." "$staging/MacOS/"
  # A build that has an icon brings it along (scripts/icons/app-icon.cs); an older one keeps the system's.
  local icon_key=""
  if [[ -f "$rel/Mindweave.icns" ]]; then
    cp "$rel/Mindweave.icns" "$staging/Resources/Mindweave.icns"
    icon_key="<key>CFBundleIconFile</key><string>Mindweave</string>"
  fi
  local commit version
  commit="$(release_field "$rel" commit)"
  # The version of the build's own commit: the working tree may be at any other.
  version="$(git -C "$ROOT" show "$commit:Directory.Build.props" 2>/dev/null | sed -nE 's:.*<Version>([^<]+)</Version>.*:\1:p' | sed -n 1p || true)"
  info_plist "$BUNDLE_ID" Mindweave "${version:-0.0.0}" "$(basename "$rel")" "$commit" "$icon_key" >"$staging/Info.plist"
  plutil -lint -s "$staging/Info.plist" || die "generated Info.plist is invalid"
  echo "$(basename "$rel")" >"$staging/Resources/release-name"

  if [[ -d "$contents" ]]; then mv "$contents" "$old"; fi
  mv "$staging" "$contents"
  rm -rf "$old"
  # Tell Launch Services the bundle changed so the Dock, Spotlight and Finder show the new version at once.
  sign_bundle "$APP_BUNDLE"
  touch "$APP_BUNDLE"
  [[ -x "$LSREGISTER" ]] && "$LSREGISTER" -f "$APP_BUNDLE" >/dev/null 2>&1 || true
  note "launcher: $APP_BUNDLE -> $(basename "$rel")"
}

has_signing() {
  security find-identity -p codesigning "$SIGNING_KEYCHAIN" 2>/dev/null | grep -qF "\"$SIGNING_NAME\""
}

# Signs a whole bundle, so macOS knows it as an application by its bundle id. The build leaves only the executable signed,
# under the name "apphost", with the Info.plist not bound: macOS then cannot list it for a permission such as
# Accessibility. With the local certificate the signature also stays the same across builds, so a permission given once
# lasts; without it the bundle is signed ad hoc, which a later build does not match. Never fatal: the bundle runs either way.
sign_bundle() {
  local bundle="$1" log identity="-" how="ad hoc (no local certificate: macOS asks for the Accessibility permission again after each build; to stop that, run: scripts/daily.sh signing)"
  local keychain=()
  if has_signing; then
    identity="$SIGNING_NAME"
    keychain=(--keychain "$SIGNING_KEYCHAIN")
    how="with \"$SIGNING_NAME\""
  fi
  log="$(mktemp "${TMPDIR:-/tmp}/mindweave-sign.XXXXXX")"
  # --deep signs the libraries in Contents/MacOS first. No hardened runtime: .NET needs its JIT, and nothing is notarized.
  if codesign --force --deep --sign "$identity" ${keychain[@]+"${keychain[@]}"} "$bundle" >"$log" 2>&1 \
      && codesign --verify --deep --strict "$bundle" >>"$log" 2>&1; then
    note "signed $(basename "$bundle") $how"
    rm -f "$log"
  else
    tail -5 "$log" >&2
    note "signing failed (log: $log); the bundle runs, but macOS may not list it for the Accessibility permission"
  fi
}

# Creates the local code-signing certificate, once, after saying what it is and how to remove it.
cmd_signing() {
  local remove="security delete-identity -c \"$SIGNING_NAME\" \"$SIGNING_KEYCHAIN\""
  if has_signing; then
    note "the certificate \"$SIGNING_NAME\" is already in $SIGNING_KEYCHAIN; nothing to do"
    note "to remove it: $remove"
    return 0
  fi
  cat <<TEXT
This creates, once, in $SIGNING_KEYCHAIN:
  a private key and a self-signed certificate named "$SIGNING_NAME",
  usable for code signing only, valid for 10 years.

publish, app, rollback and trial then sign the Mindweave bundles with it, so macOS treats every daily build
as the same application and keeps the Accessibility permission you gave it. The certificate is trusted for
nothing else, it signs nothing but these bundles, and nothing is sent anywhere.

If macOS asks whether codesign may use the key, choose "Always Allow".

To remove it later:
  $remove
Builds are then no longer signed, and macOS asks for the permission again after the next publish.

TEXT
  local answer
  read -r -p "Create it? [y/N] " answer || true
  [[ "$answer" == [yY] ]] || die "nothing created"

  local tmp pass
  tmp="$(mktemp -d "${TMPDIR:-/tmp}/mindweave-signing.XXXXXX")"
  # The key exists outside the keychain only in this folder, and only until the import.
  trap "rm -rf $(printf '%q' "$tmp")" EXIT
  pass="$(/usr/bin/openssl rand -hex 16)"
  printf '%s\n' "[req]" "distinguished_name = dn" "prompt = no" "x509_extensions = ext" \
    "[dn]" "CN = $SIGNING_NAME" \
    "[ext]" "basicConstraints = critical, CA:false" "keyUsage = critical, digitalSignature" \
    "extendedKeyUsage = critical, codeSigning" "subjectKeyIdentifier = hash" >"$tmp/req.conf"
  # /usr/bin/openssl (LibreSSL) writes a PKCS#12 the keychain can import; a newer OpenSSL would need -legacy for that.
  /usr/bin/openssl req -x509 -newkey rsa:2048 -nodes -days 3650 -config "$tmp/req.conf" \
      -keyout "$tmp/key.pem" -out "$tmp/cert.pem" 2>"$tmp/openssl.log" \
    && /usr/bin/openssl pkcs12 -export -inkey "$tmp/key.pem" -in "$tmp/cert.pem" -name "$SIGNING_NAME" \
      -out "$tmp/identity.p12" -passout "pass:$pass" 2>>"$tmp/openssl.log" \
    || { cat "$tmp/openssl.log" >&2; die "could not make the certificate; nothing created"; }
  # -T lets codesign use the key without asking each time.
  security import "$tmp/identity.p12" -k "$SIGNING_KEYCHAIN" -f pkcs12 -P "$pass" -T /usr/bin/codesign >/dev/null \
    || die "could not add the certificate to $SIGNING_KEYCHAIN; nothing created"
  has_signing || die "the certificate was added, but codesign cannot find it; remove it with: $remove"
  note "created \"$SIGNING_NAME\" in $SIGNING_KEYCHAIN"
  note "the next publish (or: scripts/daily.sh app) signs the daily build with it; give that build the Accessibility permission once more"
}

# The installed trial is the build of commit $1 on channel $2, intact and signed the way a new build would be signed now.
trial_is() {
  local release="$TRIAL_APP/Contents/MacOS" signer
  [[ "$(release_field "$release" commit)" == "$1" && "$(release_field "$release" channel)" == "$2" ]] || return 1
  [[ "$(/usr/libexec/PlistBuddy -c 'Print :LSEnvironment:MINDWEAVE_DATA_DIR' "$TRIAL_APP/Contents/Info.plist" 2>/dev/null)" == "$TRIAL_DATA" ]] || return 1
  codesign --verify --deep --strict "$TRIAL_APP" >/dev/null 2>&1 || return 1
  signer="$(codesign -dvv "$TRIAL_APP" 2>&1 | sed -n 's/^Authority=//p' | sed -n 1p)"
  if has_signing; then [[ "$signer" == "$SIGNING_NAME" ]]; else [[ -z "$signer" ]]; fi
}

trial_running() { pgrep -f "$TRIAL_APP/Contents/MacOS/Mindweave" >/dev/null 2>&1; }

bundle_release() { cat "$APP_BUNDLE/Contents/Resources/release-name" 2>/dev/null || true; }

resolve_commit() {
  git -C "$ROOT" rev-parse --verify --quiet "$1^{commit}" || die "unknown ref: $1"
}

cmd_publish() {
  local ref="$MAINLINE" accept=0 arg sha short s_new s_data name rel previous
  for arg in "$@"; do
    case "$arg" in
      --accept-upgrade) accept=1 ;;
      -*) die "unknown option $arg" ;;
      *) ref="$arg" ;;
    esac
  done
  sha="$(resolve_commit "$ref")"
  short="$(git -C "$ROOT" rev-parse --short "$sha")"
  git -C "$ROOT" merge-base --is-ancestor "$sha" "$MAINLINE" || die "$short is not merged into $MAINLINE; the daily build only takes merged commits"
  require_closed

  s_new="$(schema_of_ref "$sha")"
  s_data="$(data_schema)"
  if (( s_new < s_data )); then
    die "$short writes schema v$s_new but the daily data is v$s_data; an older build cannot open it"
  fi
  if (( s_new > s_data && s_data > 0 && accept == 0 )); then
    die "$short upgrades the daily data from v$s_data to v$s_new on first launch (the app backs it up first).
       Try it on a copy first:   scripts/daily.sh trial $ref
       then publish with:        scripts/daily.sh publish $ref --accept-upgrade"
  fi

  mkdir -p "$APP_HOME/releases"
  name="$(date +%Y%m%d-%H%M%S)-$short"
  rel="$APP_HOME/releases/$name"
  rm -rf "$rel.partial"
  build_release "$sha" "$rel.partial"
  mv "$rel.partial" "$rel"

  require_closed
  backup_db "before-publish-$short"

  previous="$(readlink "$APP_HOME/current" 2>/dev/null || true)"
  if [[ -n "$previous" ]]; then ln -sfn "$previous" "$APP_HOME/previous"; fi
  ln -sfn "releases/$name" "$APP_HOME/current"
  install_bundle "$rel"

  # Keep current, previous and the newest few; release folders are self-contained (~100 MB each).
  local keep_cur keep_prev
  keep_cur="$(basename "$(readlink "$APP_HOME/current")")"
  keep_prev="$(basename "$(readlink "$APP_HOME/previous" 2>/dev/null || echo none)")"
  ls -1 "$APP_HOME/releases" | grep -v '\.partial$' | sort -r | tail -n +$((KEEP_RELEASES + 1)) | while IFS= read -r old; do
    [[ "$old" == "$keep_cur" || "$old" == "$keep_prev" ]] || rm -rf "${APP_HOME:?}/releases/$old"
  done

  if (( s_new > s_data && s_data > 0 )); then
    note "daily build is now $short (schema v$s_new); the data (v$s_data) is upgraded on its next launch"
  else
    note "daily build is now $short (schema v$s_new)"
  fi
  note "start it from the Dock or with: scripts/daily.sh run"
}

cmd_trial() {
  local ref="$MAINLINE" with_backups="" rebuild="" channel="$CHANNEL" app sha trial data
  for arg in "$@"; do
    case "$arg" in
      --with-backups) with_backups=1 ;;
      --own-keys) channel="$TRIAL_CHANNEL" ;;
      --rebuild) rebuild=1 ;;
      *) ref="$arg" ;;
    esac
  done
  if [[ "$ref" != "current" ]] && trial_running; then die "a trial is open; quit Mindweave Trial first"; fi
  trial="$(cd "$(mktemp -d "${TMPDIR:-/tmp}/mindweave-trial.XXXXXX")" && pwd -P)"
  if [[ "$ref" == "current" ]]; then
    [[ "$channel" == "$CHANNEL" ]] || die "--own-keys needs a build of its own; name a commit or branch instead of current"
    app="$APP_BUNDLE/Contents/MacOS"
    [[ -x "$app/Mindweave" ]] || die "no current daily build; run: scripts/daily.sh app"
  else
    sha="$(resolve_commit "$ref")"
    # A bundle of its own, so macOS treats the trial as an application: its menu-bar item, and permissions such as
    # Accessibility asked for in its own name (not the terminal's). Its bundle id is not the daily one, so a permission
    # given to the trial is not given to the daily app. Built beside the data, then installed at TRIAL_APP.
    local staged="$trial/Mindweave Trial.app" version
    if [[ -z "$rebuild" ]] && trial_is "$sha" "$channel"; then
      # The same build again: macOS knows it, so the keychain and the permissions it was given do not ask again.
      note "reusing the trial build of $(git -C "$ROOT" rev-parse --short "$sha") at $TRIAL_APP (--rebuild builds it again)"
    else
      build_release "$sha" "$staged/Contents/MacOS" "$channel"
      version="$(git -C "$ROOT" show "$sha:Directory.Build.props" 2>/dev/null | sed -nE 's:.*<Version>([^<]+)</Version>.*:\1:p' | sed -n 1p || true)"
      info_plist "$TRIAL_BUNDLE_ID" "Mindweave Trial" "${version:-0.0.0}" "trial" "$sha" \
        "<key>LSEnvironment</key><dict><key>MINDWEAVE_DATA_DIR</key><string>$(xml_text "$TRIAL_DATA")</string></dict>" >"$staged/Contents/Info.plist"
      plutil -lint -s "$staged/Contents/Info.plist" || die "generated Info.plist is invalid"
      sign_bundle "$staged"
      if trial_running; then die "a trial was opened while this one was building; quit it and run this again"; fi
      mkdir -p "$(dirname "$TRIAL_APP")"
      rm -rf "$TRIAL_APP"
      mv "$staged" "$TRIAL_APP"
      [[ -x "$LSREGISTER" ]] && "$LSREGISTER" -f "$TRIAL_APP" >/dev/null 2>&1 || true
    fi
  fi
  # The daily build of `current` runs from this script with the copy in the temporary folder; a trial build always on its own.
  if [[ "$ref" == "current" ]]; then
    data="$trial/data"
  else
    data="$TRIAL_DATA"
    [[ -n "$data" && "$data" != "$DATA" && "$data" != "$(dirname "$DATA")" ]] || die "the trial data folder must be one of its own: $data"
    rm -rf "$data"
  fi
  mkdir -p "$data"
  if [[ -f "$DB" ]]; then
    sqlite3 "$DB" ".backup '$data/mindweave.db'"
  fi
  # The attachments' originals (an APFS clone where possible) and the interface language, which are beside the database.
  if [[ -d "$DATA/resources" ]]; then
    mkdir "$data/resources"
    cp -cR "$DATA/resources/." "$data/resources/" 2>/dev/null || cp -R "$DATA/resources/." "$data/resources/" \
      || note "not every attachment could be copied (the daily app may be writing one)"
  fi
  if [[ -f "$DATA/language" ]]; then cp "$DATA/language" "$data/language"; fi
  # The app's own backups (with the attachment copies beside them) and the databases a restore replaced, for trying what
  # works on them, such as erasing deleted content (D2). APFS clones where possible, so they take no extra space.
  if [[ -n "$with_backups" ]]; then
    if [[ -d "$DATA/backups" ]]; then
      mkdir "$data/backups"
      cp -cR "$DATA/backups/." "$data/backups/" 2>/dev/null || cp -R "$DATA/backups/." "$data/backups/" \
        || note "not every backup could be copied"
    fi
    for replaced in "$DATA"/mindweave.db.replaced-*; do
      [[ -e "$replaced" ]] || continue
      cp -c "$replaced" "$data/" 2>/dev/null || cp "$replaced" "$data/" || note "could not copy $(basename "$replaced")"
    done
  fi
  if [[ "$ref" == "current" ]]; then
    note "trial data (a copy; delete when done): $data"
  else
    note "trial data (a copy, replaced by the next trial; opened again by macOS, the trial still uses it): $data"
  fi
  if [[ "$channel" == "$CHANNEL" ]]; then
    note "the trial build uses the daily keychain entries, so your saved API keys work in it"
  else
    note "the trial build has a channel of its own ($channel): it cannot reach the daily keychain entries, and saved API keys do not work in it"
  fi
  if [[ "$ref" == "current" ]]; then
    MINDWEAVE_DATA_DIR="$data" exec "$app/Mindweave"
  fi
  note "the trial runs as \"Mindweave Trial\": $TRIAL_APP"
  note "its output is in $trial/output.log; this waits until it quits"
  open -n -W --env "MINDWEAVE_DATA_DIR=$data" --stdout "$trial/output.log" --stderr "$trial/output.log" "$TRIAL_APP"
}

cmd_run() {
  [[ -x "$APP_BUNDLE/Contents/MacOS/Mindweave" ]] || die "no launcher yet; run: scripts/daily.sh publish (or app)"
  open "$APP_BUNDLE"
  note "started $(bundle_release)"
}

# Rebuilds the launcher from the current release without building anything (first install, or after a mishap).
cmd_app() {
  local cur
  cur="$(readlink "$APP_HOME/current" 2>/dev/null || true)"
  [[ -n "$cur" && -d "$APP_HOME/$cur" ]] || die "no current daily build; run: scripts/daily.sh publish"
  require_closed
  local s_cur s_data
  s_cur="$(release_field "$APP_HOME/$cur" schema)"
  s_data="$(data_schema)"
  (( s_cur >= s_data )) || die "the current build writes schema v$s_cur but the data is v$s_data; publish a newer build"
  install_bundle "$APP_HOME/$cur"
}

cmd_rollback() {
  local prev cur s_prev s_data
  prev="$(readlink "$APP_HOME/previous" 2>/dev/null || true)"
  cur="$(readlink "$APP_HOME/current" 2>/dev/null || true)"
  [[ -n "$prev" && -d "$APP_HOME/$prev" ]] || die "no previous build to roll back to"
  require_closed
  s_prev="$(release_field "$APP_HOME/$prev" schema)"
  s_data="$(data_schema)"
  ln -sfn "$prev" "$APP_HOME/current"
  ln -sfn "$cur" "$APP_HOME/previous"
  install_bundle "$APP_HOME/$prev"
  note "daily build is now $(basename "$prev"); $(basename "$cur") kept as previous"
  # Health check 0.7 P1-3: a restore in the newer build upgrades the restored backup again, so the way back from an
  # upgrade is the older build's own "newer version" page. The older build never writes to newer data.
  if (( s_prev < s_data )); then
    note "the data is already v$s_data and this build reads up to v$s_prev, so it opens on its page
       \"数据来自更新版本的 Mindweave\" and does not write to the data. To go back, restore there the backup made
       before the upgrade (mindweave-v<the old version>-<time>.db, in the list the page shows); entries written since
       are not in it. The newer data stays in the data folder as data
       replaced by a restore, and a newer build restores it from 设置 › 数据与存储.
       To return to the newer build instead: scripts/daily.sh rollback"
  fi
}

cmd_status() {
  local which
  for which in current previous; do
    if [[ -e "$APP_HOME/$which/release.txt" ]]; then
      echo "$which: $(basename "$(readlink "$APP_HOME/$which")")  schema v$(release_field "$APP_HOME/$which" schema)  $(release_field "$APP_HOME/$which" subject)"
    else
      echo "$which: none"
    fi
  done
  local installed
  installed="$(bundle_release)"
  if [[ -z "$installed" ]]; then
    echo "launcher: $APP_BUNDLE  not installed; run: scripts/daily.sh app"
  elif [[ "$installed" != "$(basename "$(readlink "$APP_HOME/current" 2>/dev/null)")" ]]; then
    echo "launcher: $APP_BUNDLE  runs $installed, NOT the current build; run: scripts/daily.sh app"
  else
    echo "launcher: $APP_BUNDLE  (current build)"
  fi
  echo "data:     $DATA  (schema v$(data_schema))$(app_running && echo ', open now')"
  echo "main:     $MAINLINE at $(git -C "$ROOT" rev-parse --short "$MAINLINE")  schema v$(schema_of_ref "$MAINLINE")"
  echo "backups:  $BACKUP_DIR"
  ls -1t "$BACKUP_DIR"/mindweave-v*.db 2>/dev/null | head -3 | sed 's/^/  /' || true
  same_volume_warning
}

case "${1:-}" in
  publish) shift; cmd_publish "$@" ;;
  trial) shift; cmd_trial "$@" ;;
  run) cmd_run ;;
  rollback) cmd_rollback ;;
  app) cmd_app ;;
  backup) backup_db manual ;;
  status) cmd_status ;;
  signing) cmd_signing ;;
  *) sed -n '2,15p' "$0"; exit 64 ;;
esac
