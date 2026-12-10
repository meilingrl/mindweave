#!/usr/bin/env bash
# Builds the downloadable Mindweave release on this Mac: macOS (Apple silicon) and Windows (x64), with checksums.
#
#   scripts/release.sh build [--version X.Y.Z] [--unsigned]   build both, then run `check` on them
#   scripts/release.sh check [X.Y.Z] [--unsigned]             unpack the built zips and check them again
#   scripts/release.sh signing                                create, once, the certificate releases are signed with
#
# build takes the committed tree only: it refuses when the working tree has changes or untracked files, and it builds
# from `git archive HEAD`. The version is the one in Directory.Build.props. HEAD must carry the tag v<version>;
# without the tag, --version must name that same version, to say the build is meant for an untagged commit.
#
# What it makes, in artifacts/release/<version>/ (ignored by git):
#   Mindweave-<version>-macos-arm64.zip    Mindweave.app: Apple silicon, macOS 13 or later, signed, not notarized
#   Mindweave-<version>-windows-x64.zip    a folder "Mindweave" holding Mindweave.exe and its runtime; not signed
#   SHA256SUMS.txt                         `shasum -a 256` lines for both zips
# Both are Release builds, self-contained, on the channel "release" (data, keychain entries and the single-instance
# identity of published builds). It prints the upload command and runs nothing that leaves the machine.
#
# Signing: macOS ties permissions such as Accessibility, and the keychain ties saved keys, to an application's
# signature. The release is signed with one self-signed certificate, "Mindweave Release Signing", so a permission given
# once lasts across updates. It is not the daily build's certificate, so the two never share permissions. `signing`
# creates it in the login keychain; build stops before building anything when it is missing.
#
# --unsigned is a trial of the script itself: the bundle is signed ad hoc instead, and everything goes to
# artifacts/release/<version>-unsigned/ with "-unsigned" in each name and a NOT-FOR-RELEASE.txt. It is never uploaded.
#
# Environment: MINDWEAVE_RELEASE_SIGNING_KEYCHAIN (the keychain holding the certificate; default the login keychain;
# for testing only).
set -euo pipefail

# The bundle id of the release: macOS keys permissions, the login item and saved state to it. Never change it, or
# every user's permissions and login item are lost at the next update. It is not the daily or trial build's id.
BUNDLE_ID="io.github.meilingrl.mindweave"
MIN_MACOS="13.0"
CHANNEL="release"
SIGNING_NAME="Mindweave Release Signing"
SIGNING_KEYCHAIN="${MINDWEAVE_RELEASE_SIGNING_KEYCHAIN:-$HOME/Library/Keychains/login.keychain-db}"
WINDOWS_FOLDER="Mindweave"
# Names that must never reach a build for others (AGENTS.md "Releases and channels"): development lines, the owner's
# own builds and channels. Written so this file does not match itself.
DEV_NAMES='claude[-_ ]?auto|codex|daily|trial|local[.]mindweave|track[/]'

ROOT="$(git -C "$(dirname "$0")" rev-parse --show-toplevel)"
PROPS="$ROOT/Directory.Build.props"

die() { echo "release: $*" >&2; exit 1; }
note() { echo "release: $*"; }

[[ "$(uname -s)" == "Darwin" ]] || die "macOS only (it signs and zips the macOS bundle)"

props_version() {
  sed -nE 's:.*<Version>([^<]+)</Version>.*:\1:p' "$PROPS" | sed -n 1p
}

# The folder and the suffix of the asset names: a trial of the script is kept apart and named so.
out_dir() { if [[ -n "$2" ]]; then echo "$ROOT/artifacts/release/$1-unsigned"; else echo "$ROOT/artifacts/release/$1"; fi; }
mac_asset() { echo "Mindweave-$1-macos-arm64${2:+-unsigned}.zip"; }
win_asset() { echo "Mindweave-$1-windows-x64${2:+-unsigned}.zip"; }

has_signing() {
  security find-identity -p codesigning "$SIGNING_KEYCHAIN" 2>/dev/null | grep -qF "\"$SIGNING_NAME\""
}

setup_text() {
  cat <<TEXT
The release signing certificate "$SIGNING_NAME" is not in $SIGNING_KEYCHAIN.
Create it once (it asks before it changes anything):

  scripts/release.sh signing

then run this again. To try the script without it: scripts/release.sh build --unsigned
TEXT
}

# The Info.plist of the release bundle. As daily.sh's, with the release's id and minimum system, and no environment.
xml_text() { local v="${1//&/&amp;}"; v="${v//</&lt;}"; printf '%s' "${v//>/&gt;}"; }

info_plist() {
  local version="$1" commit="$2"
  cat <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>CFBundleName</key><string>Mindweave</string>
  <key>CFBundleDisplayName</key><string>Mindweave</string>
  <key>CFBundleIdentifier</key><string>$BUNDLE_ID</string>
  <key>CFBundleExecutable</key><string>Mindweave</string>
  <key>CFBundleIconFile</key><string>Mindweave</string>
  <key>CFBundlePackageType</key><string>APPL</string>
  <key>CFBundleInfoDictionaryVersion</key><string>6.0</string>
  <key>CFBundleShortVersionString</key><string>$(xml_text "$version")</string>
  <key>CFBundleVersion</key><string>$(xml_text "$version")</string>
  <key>MindweaveCommit</key><string>$(xml_text "$commit")</string>
  <key>LSMinimumSystemVersion</key><string>$MIN_MACOS</string>
  <key>LSApplicationCategoryType</key><string>public.app-category.productivity</string>
  <key>NSHighResolutionCapable</key><true/>
  <key>NSPrincipalClass</key><string>NSApplication</string>
</dict>
</plist>
PLIST
}

# The channel a build was stamped with. The attribute blob is the length-prefixed key then the length-prefixed value,
# so this matches the exact value (as in daily.sh).
stamped_with() {
  CHANNEL_STAMP="$2" perl -0777 -ne 'my $c = $ENV{CHANNEL_STAMP}; exit(/MindweaveChannel\Q@{[chr(length $c)]}$c\E(?!-)/ ? 0 : 1)' "$1"
}

publish() {
  local src="$1" rid="$2" out="$3" sha="$4" log="$1/publish-$2.log"
  note "building $(git -C "$ROOT" log -1 --format='%h %s' "$sha") for $rid ..."
  # The channel is passed even though Release defaults to it: an environment variable of that name would win otherwise.
  if ! MSBUILDDISABLENODEREUSE=1 dotnet publish "$src/src/Mindweave.Desktop" -c Release -r "$rid" --self-contained -m:4 \
      -p:MindweaveChannel="$CHANNEL" -p:SourceRevisionId="$sha" \
      -p:MindweaveCommitDate="$(git -C "$ROOT" log -1 --format=%cs "$sha")" -o "$out" -nologo -v quiet >"$log" 2>&1; then
    tail -30 "$log" >&2
    die "build for $rid failed (log: $log)"
  fi
  stamped_with "$out/Mindweave.dll" "$CHANNEL" || die "the $rid build is not stamped with channel $CHANNEL; refusing"
}

sign_release() {
  local bundle="$1" unsigned="$2" log
  log="$(mktemp "${TMPDIR:-/tmp}/mindweave-release-sign.XXXXXX")"
  local identity=(--sign "$SIGNING_NAME" --keychain "$SIGNING_KEYCHAIN")
  [[ -z "$unsigned" ]] || identity=(--sign -)
  # --deep signs the libraries in Contents/MacOS first. No hardened runtime: .NET needs its JIT, and nothing is notarized.
  if codesign --force --deep "${identity[@]}" "$bundle" >"$log" 2>&1 && codesign --verify --deep --strict "$bundle" >>"$log" 2>&1; then
    rm -f "$log"
  else
    cat "$log" >&2
    die "signing failed (log: $log)"
  fi
}

cmd_build() {
  local given="" unsigned="" arg
  while (( $# )); do
    case "$1" in
      --version) [[ $# -ge 2 ]] || die "--version needs a version"; given="$2"; shift ;;
      --version=*) given="${1#--version=}" ;;
      --unsigned) unsigned=1 ;;
      *) die "unknown argument $1" ;;
    esac
    shift
  done

  local version sha out
  version="$(props_version)"
  [[ "$version" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]] || die "cannot read the version from Directory.Build.props (found '$version')"
  [[ -z "$(git -C "$ROOT" status --porcelain)" ]] || die "the working tree is not clean; commit or remove the changes first (git status)"
  sha="$(git -C "$ROOT" rev-parse HEAD)"
  if [[ -n "$given" ]]; then
    [[ "$given" == "$version" ]] || die "--version $given does not match Directory.Build.props ($version)"
  elif ! git -C "$ROOT" tag --points-at HEAD | grep -qx "v$version"; then
    die "HEAD ($(git -C "$ROOT" rev-parse --short HEAD)) is not tagged v$version; tag it, or pass --version $version to build it untagged"
  fi
  if [[ -z "$unsigned" ]] && ! has_signing; then
    setup_text >&2
    exit 1
  fi
  for tool in dotnet codesign ditto shasum zip perl plutil; do
    command -v "$tool" >/dev/null || die "$tool is not installed"
  done

  out="$(out_dir "$version" "$unsigned")"
  rm -rf "${out:?}"
  mkdir -p "$out"
  local work src
  # Physical paths: /var and /tmp are symlinks on macOS, and the build mixes both spellings otherwise.
  work="$(cd "$(mktemp -d "${TMPDIR:-/tmp}/mindweave-release.XXXXXX")" && pwd -P)"
  src="$work/src"
  mkdir "$src"
  git -C "$ROOT" archive "$sha" | tar -x -C "$src"

  # macOS: the publish folder becomes Contents/MacOS of a bundle, which is then signed as a whole and zipped with ditto,
  # which keeps the signature (a bundle changed after signing is reported as damaged).
  local app="$work/mac/Mindweave.app"
  publish "$src" osx-arm64 "$app/Contents/MacOS" "$sha"
  mkdir -p "$app/Contents/Resources"
  mv "$app/Contents/MacOS/Mindweave.icns" "$app/Contents/Resources/Mindweave.icns" || die "the build has no Mindweave.icns"
  cp "$src/LICENSE" "$app/Contents/Resources/LICENSE"
  info_plist "$version" "$sha" >"$app/Contents/Info.plist"
  plutil -lint -s "$app/Contents/Info.plist" || die "generated Info.plist is invalid"
  sign_release "$app" "$unsigned"
  ditto -c -k --keepParent "$app" "$out/$(mac_asset "$version" "$unsigned")"

  # Windows: one top folder of a fixed name, so an update unpacks over the same path (the sign-in entry points at it).
  local win="$work/win/$WINDOWS_FOLDER"
  publish "$src" win-x64 "$win" "$sha"
  rm -f "$win/Mindweave.icns"
  cp "$src/LICENSE" "$win/LICENSE.txt"
  (cd "$work/win" && zip -q -r -X "$out/$(win_asset "$version" "$unsigned")" "$WINDOWS_FOLDER")

  (cd "$out" && shasum -a 256 "$(mac_asset "$version" "$unsigned")" "$(win_asset "$version" "$unsigned")" >SHA256SUMS.txt)
  if [[ -n "$unsigned" ]]; then
    printf '%s\n' "A trial of scripts/release.sh, signed ad hoc. Not for release: never upload these files." >"$out/NOT-FOR-RELEASE.txt"
  fi
  # A self-contained build carries the .NET runtime of the SDK that built it, and nothing else patches it: say which one.
  local runtime
  runtime="$(perl -0777 -ne 'print $1 if /"Microsoft\.NETCore\.App",\s*"version":\s*"([^"]+)"/' "$app/Contents/MacOS/Mindweave.runtimeconfig.json" 2>/dev/null || true)"
  rm -rf "$work"
  cmd_check "$version" ${unsigned:+--unsigned}

  echo
  note "made, from $(git -C "$ROOT" rev-parse --short "$sha") (version $version, .NET runtime ${runtime:-unknown}):"
  (cd "$out" && ls -l | awk 'NR > 1 { printf "  %-48s %6.1f MB\n", $9, $5 / 1048576 }')
  if [[ -n "$unsigned" ]]; then
    note "NOT FOR RELEASE: a trial build signed ad hoc, in $out"
    return 0
  fi
  cat <<TEXT

To upload, as a draft that you then read and publish on GitHub (not run by this script):

  gh release create v$version --draft --verify-tag --title "Mindweave $version" --notes-file <release notes> \\
    "$out/$(mac_asset "$version" "")" \\
    "$out/$(win_asset "$version" "")" \\
    "$out/SHA256SUMS.txt"
TEXT
}

# Unpacks each zip of a built release into a temporary folder and checks it. Exits non-zero on the first failure.
cmd_check() {
  local version="" unsigned="" arg
  for arg in "$@"; do
    case "$arg" in
      --unsigned) unsigned=1 ;;
      -*) die "unknown option $arg" ;;
      *) version="$arg" ;;
    esac
  done
  [[ -n "$version" ]] || version="$(props_version)"
  local out mac win tmp
  out="$(out_dir "$version" "$unsigned")"
  mac="$(mac_asset "$version" "$unsigned")"
  win="$(win_asset "$version" "$unsigned")"
  [[ -d "$out" ]] || die "nothing built for $version: $out"
  tmp="$(cd "$(mktemp -d "${TMPDIR:-/tmp}/mindweave-release-check.XXXXXX")" && pwd -P)"
  # shellcheck disable=SC2064
  trap "rm -rf $(printf '%q' "$tmp")" EXIT
  fail() { echo "release: check FAILED: $*" >&2; exit 1; }
  ok() { echo "  ok  $*"; }

  echo "release: checking $out"
  [[ -f "$out/SHA256SUMS.txt" ]] || fail "SHA256SUMS.txt is missing"
  (cd "$out" && shasum -a 256 -c -s SHA256SUMS.txt) || fail "a checksum does not match"
  [[ "$(awk '{ print $2 }' "$out/SHA256SUMS.txt" | sort | tr '\n' ' ')" == "$(printf '%s\n' "$mac" "$win" | sort | tr '\n' ' ')" ]] \
    || fail "SHA256SUMS.txt does not list exactly $mac and $win"
  ok "checksums of $mac and $win"

  local names
  names="$(unzip -Z1 "$out/$mac"; unzip -Z1 "$out/$win")"
  ! grep -qiE "$DEV_NAMES" <<<"$names" || fail "development or channel names in file names: $(grep -iE "$DEV_NAMES" <<<"$names" | head -3 | tr '\n' ' ')"
  ! grep -qE '(^|/)(__MACOSX|\.DS_Store)' <<<"$names" || fail "macOS litter (__MACOSX or .DS_Store) in a zip"
  # The macOS zip keeps extended attributes as ._ entries, which Finder and ditto put back on unpacking: codesign keeps
  # the signatures of the files in Contents/MacOS that are not programs (the .NET libraries) there. The Windows zip has none.
  ! unzip -Z1 "$out/$win" | grep -qE '(^|/)\._' || fail "macOS attribute files (._) in the Windows zip"
  ok "no development, channel or macOS litter names in the zips"

  # macOS
  ditto -x -k "$out/$mac" "$tmp/mac"
  [[ "$(ls -A "$tmp/mac")" == "Mindweave.app" ]] || fail "$mac does not hold exactly Mindweave.app"
  local app="$tmp/mac/Mindweave.app" plist="$tmp/mac/Mindweave.app/Contents/Info.plist" key want got
  plutil -lint -s "$plist" || fail "Info.plist is invalid"
  for pair in "CFBundleIdentifier=$BUNDLE_ID" "CFBundleName=Mindweave" "CFBundleDisplayName=Mindweave" \
      "CFBundleExecutable=Mindweave" "CFBundleShortVersionString=$version" "CFBundleVersion=$version" \
      "LSMinimumSystemVersion=$MIN_MACOS" "CFBundleIconFile=Mindweave"; do
    key="${pair%%=*}"; want="${pair#*=}"
    got="$(/usr/libexec/PlistBuddy -c "Print :$key" "$plist" 2>/dev/null || true)"
    [[ "$got" == "$want" ]] || fail "Info.plist $key is '$got', not '$want'"
  done
  got="$(/usr/libexec/PlistBuddy -c "Print :MindweaveCommit" "$plist" 2>/dev/null || true)"
  [[ "$got" =~ ^[0-9a-f]{40}$ ]] || fail "Info.plist MindweaveCommit is '$got', not a commit"
  ! grep -qiE "$DEV_NAMES|<string>dev</string>|LSEnvironment" "$plist" || fail "Info.plist names a development build or channel"
  ok "Info.plist: $BUNDLE_ID, version $version, macOS $MIN_MACOS or later, commit ${got:0:7}"
  [[ -x "$app/Contents/MacOS/Mindweave" ]] || fail "Contents/MacOS/Mindweave is missing or not executable"
  [[ -f "$app/Contents/Resources/Mindweave.icns" ]] || fail "the icon is missing"
  lipo -archs "$app/Contents/MacOS/Mindweave" 2>/dev/null | grep -qx arm64 || fail "the executable is not arm64 only"
  stamped_with "$app/Contents/MacOS/Mindweave.dll" "$CHANNEL" || fail "the macOS build is not on channel $CHANNEL"
  ok "Mindweave.app: arm64 executable, icon, channel $CHANNEL"
  codesign --verify --deep --strict "$app" 2>"$tmp/codesign.log" || { cat "$tmp/codesign.log" >&2; fail "codesign --verify --deep --strict"; }
  local signer
  signer="$(codesign -dvv "$app" 2>&1 | sed -n 's/^Authority=//p' | sed -n 1p)"
  if [[ -n "$unsigned" ]]; then
    [[ -z "$signer" ]] || fail "a trial build is signed by '$signer', expected ad hoc"
    ok "signature valid (ad hoc: NOT FOR RELEASE)"
  else
    [[ "$signer" == "$SIGNING_NAME" ]] || fail "signed by '${signer:-ad hoc}', not \"$SIGNING_NAME\""
    ok "signature valid, by \"$SIGNING_NAME\""
  fi

  # Windows
  unzip -q "$out/$win" -d "$tmp/win"
  [[ "$(ls -A "$tmp/win")" == "$WINDOWS_FOLDER" ]] || fail "$win does not hold exactly one folder $WINDOWS_FOLDER"
  [[ -f "$tmp/win/$WINDOWS_FOLDER/Mindweave.exe" ]] || fail "Mindweave.exe is missing"
  [[ "$(head -c 2 "$tmp/win/$WINDOWS_FOLDER/Mindweave.exe")" == "MZ" ]] || fail "Mindweave.exe is not a Windows program"
  stamped_with "$tmp/win/$WINDOWS_FOLDER/Mindweave.dll" "$CHANNEL" || fail "the Windows build is not on channel $CHANNEL"
  ok "$WINDOWS_FOLDER/Mindweave.exe, channel $CHANNEL"

  # Text files in both (configuration, licences): no development or channel names.
  local marked
  marked="$(grep -rIl -i -E "$DEV_NAMES" "$tmp/mac" "$tmp/win" | sed "s|^$tmp/||" || true)"
  [[ -z "$marked" ]] || fail "development or channel names in: $(echo "$marked" | head -3 | tr '\n' ' ')"
  ok "no development or channel names in the text files"
  echo "release: check passed"
  rm -rf "$tmp"
  trap - EXIT
}

# Creates the release code-signing certificate, once, after saying what it is and how to remove it (as daily.sh's).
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

scripts/release.sh build then signs the released Mindweave.app with it, so macOS treats every release as the same
application and users keep the Accessibility permission and keychain access across updates. It is separate from the
daily build's certificate. It is trusted for nothing else, and nothing is sent anywhere.

Keep it: a release signed with another certificate counts as a new application, and every user is asked again.
Back it up from Keychain Access (File > Export Items) to a place only you can reach.

If macOS asks whether codesign may use the key, choose "Always Allow".

To remove it later:
  $remove

TEXT
  local answer
  read -r -p "Create it? [y/N] " answer || true
  [[ "$answer" == [yY] ]] || die "nothing created"

  local tmp pass
  tmp="$(mktemp -d "${TMPDIR:-/tmp}/mindweave-release-signing.XXXXXX")"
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
}

case "${1:-}" in
  build) shift; cmd_build "$@" ;;
  check) shift; cmd_check "$@" ;;
  signing) shift; [[ $# -eq 0 ]] || die "signing takes no arguments"; cmd_signing ;;
  *) sed -n '2,6p' "$0"; exit 64 ;;
esac
