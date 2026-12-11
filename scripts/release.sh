#!/usr/bin/env bash
# Builds the downloadable Mindweave release on this Mac: macOS (Apple silicon) and Windows (x64), with checksums.
#
#   scripts/release.sh build [--unsigned [--version X.Y.Z]]   build both, then run `check` on them
#   scripts/release.sh check [X.Y.Z] [--unsigned]             unpack the built zips and check them again
#   scripts/release.sh signing                                create, once, the certificate releases are signed with
#
# build takes the committed tree only: it refuses when the working tree has changes or untracked files, and it builds
# from `git archive HEAD`. The version is the one in Directory.Build.props. A release is built only from the commit
# that carries the tag v<version>, and its check requires the app to hold that same commit. A trial (--unsigned) may
# build any commit; an untagged one needs --version naming the version, to say so.
#
# What it makes, in artifacts/release/<version>/ (ignored by git):
#   Mindweave-<version>-macos-arm64.zip    Mindweave.app: Apple silicon, macOS 15 or later, signed, not notarized
#   Mindweave-<version>-windows-x64.zip    a folder "Mindweave" holding Mindweave.exe and its runtime; not signed
#   SHA256SUMS.txt                         `shasum -a 256` lines for both zips
# Both are Release builds, self-contained, on the channel "release" (data, keychain entries and the single-instance
# identity of published builds). It prints the upload command and runs nothing that leaves the machine.
#
# Signing: macOS ties permissions such as Accessibility to an application's signature. The release is signed with one
# self-signed certificate, "Mindweave Release Signing", so a permission given once lasts across updates. `signing`
# creates it in the login keychain and records its SHA-1 fingerprint (public) in scripts/release-signing.sha1, which is
# committed. build signs with that exact certificate and stops before building anything when it is missing; check
# compares the certificate in the app with the fingerprint, so a new key under the same name cannot slip through.
# Saved keys are a separate matter: without an Apple team ID, macOS may tie a keychain item to one build and ask the
# user once after an update whether Mindweave may read it. That is not verified either way.
#
# --unsigned is a trial of the script itself: the bundle is signed ad hoc instead, and everything goes to
# artifacts/release/<version>-unsigned/ with "-unsigned" in each name and a NOT-FOR-RELEASE.txt. It is never uploaded.
#
# Environment: MINDWEAVE_RELEASE_SIGNING_KEYCHAIN (the keychain holding the certificate; default the login keychain;
# for testing only).
set -euo pipefail

# The bundle id of the release: macOS keys permissions, the login item and saved state to it. Never change it, or
# every user's permissions and login item are lost at the next update.
BUNDLE_ID="io.github.meilingrl.mindweave"
MIN_MACOS="15.0"
CHANNEL="release"
SIGNING_NAME="Mindweave Release Signing"
SIGNING_KEYCHAIN="${MINDWEAVE_RELEASE_SIGNING_KEYCHAIN:-$HOME/Library/Keychains/login.keychain-db}"
WINDOWS_FOLDER="Mindweave"
# Names that must never reach a build for others (AGENTS.md "Releases and channels"): development lines, the owner's
# own builds and channels. File names and text files are held to all of them. The strings in Mindweave's own
# libraries are held to a narrower list, since "daily" and "trial" are ordinary words there ("Daily token usage");
# its last name is the Chinese for "daily build".
DEV_NAMES='claude[-_ ]?auto|codex|daily|trial|local[.]mindweave|track[/]'
LIBRARY_DEV_NAMES='claude[-_ ]?auto|codex|daily build|local[.]mindweave|track[/]|\x{65E5}\x{5E38}\x{6784}\x{5EFA}'

ROOT="$(git -C "$(dirname "$0")" rev-parse --show-toplevel)"
PROPS="$ROOT/Directory.Build.props"
FINGERPRINT_FILE="$ROOT/scripts/release-signing.sha1"

die() { echo "release: $*" >&2; exit 1; }
note() { echo "release: $*"; }

# Temporary folders are removed however the script ends: the build's holds the source export and both builds.
TEMP_DIRS=()
cleanup() {
  local d
  for d in ${TEMP_DIRS[@]+"${TEMP_DIRS[@]}"}; do rm -rf "$d"; done
}
trap cleanup EXIT
# Sets TEMP_DIR to a new temporary folder. Not called in $( ), so the folder is remembered for cleanup.
new_temp_dir() {
  # Physical paths: /var and /tmp are symlinks on macOS, and the build mixes both spellings otherwise.
  TEMP_DIR="$(cd "$(mktemp -d "${TMPDIR:-/tmp}/mindweave-release-$1.XXXXXX")" && pwd -P)"
  TEMP_DIRS+=("$TEMP_DIR")
}

[[ "$(uname -s)" == "Darwin" ]] || die "macOS only (it signs and zips the macOS bundle)"

props_version() {
  sed -nE 's:.*<Version>([^<]+)</Version>.*:\1:p' "$PROPS" | sed -n 1p
}

# The folder and the suffix of the asset names: a trial of the script is kept apart and named so.
out_dir() { if [[ -n "$2" ]]; then echo "$ROOT/artifacts/release/$1-unsigned"; else echo "$ROOT/artifacts/release/$1"; fi; }
mac_asset() { echo "Mindweave-$1-macos-arm64${2:+-unsigned}.zip"; }
win_asset() { echo "Mindweave-$1-windows-x64${2:+-unsigned}.zip"; }

# The SHA-1 fingerprint of the release certificate as recorded in the repository, in capitals; empty when none is.
recorded_fingerprint() {
  [[ -f "$FINGERPRINT_FILE" ]] || return 0
  local fp
  fp="$(grep -vE '^[[:space:]]*(#|$)' "$FINGERPRINT_FILE" | tr -d '[:space:]' | tr '[:lower:]' '[:upper:]' || true)"
  [[ "$fp" =~ ^[0-9A-F]{40}$ ]] || die "scripts/release-signing.sha1 does not hold one SHA-1 fingerprint"
  echo "$fp"
}

# The SHA-1 fingerprints of the code-signing identities named "Mindweave Release Signing" in the keychain, one a line.
keychain_fingerprints() {
  { security find-identity -p codesigning "$SIGNING_KEYCHAIN" 2>/dev/null \
      | grep -F "\"$SIGNING_NAME\"" | sed -nE 's/^ *[0-9]+\) ([0-9A-F]{40}) .*/\1/p' | sort -u; } || true
}

# Why a release cannot be signed, given the recorded fingerprint (or none).
setup_text() {
  if [[ -z "$1" ]]; then
    cat <<TEXT
No release signing certificate is recorded in scripts/release-signing.sha1.
Create it once (it asks before it changes anything), then commit the file it writes:

  scripts/release.sh signing

then run this again. To try the script without it: scripts/release.sh build --unsigned
TEXT
  else
    cat <<TEXT
The release signing certificate "$SIGNING_NAME" with the recorded fingerprint
  $1
is not in $SIGNING_KEYCHAIN.
Import its backup (Keychain Access > File > Import Items) into that keychain, then run this again.
Do not create a new one: macOS would treat the next release as a new application for every user.
TEXT
  fi
}

# The Info.plist of the release bundle, with the release's id and minimum system, and no environment.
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
# so this matches the exact value.
stamped_with() {
  CHANNEL_STAMP="$2" perl -0777 -ne 'my $c = $ENV{CHANNEL_STAMP}; exit(/MindweaveChannel\Q@{[chr(length $c)]}$c\E(?!-)/ ? 0 : 1)' "$1"
}

# Prints the first development name found in the strings of the given libraries (read as UTF-8, and as UTF-16 at both
# byte alignments, as .NET keeps its string literals) as "file: text around it"; prints nothing when there is none.
library_dev_names() {
  PATTERN="$LIBRARY_DEV_NAMES" perl -MEncode -e '
    binmode STDOUT, ":encoding(UTF-8)";
    my $p = qr/$ENV{PATTERN}/i;
    for my $file (@ARGV) {
      open my $f, "<:raw", $file or die "$file: $!\n";
      my $d = do { local $/; <$f> };
      for my $text (decode("UTF-8", $d), decode("UTF-16LE", $d), decode("UTF-16LE", substr($d, 1))) {
        next unless $text =~ $p;
        my $at = $-[0] < 30 ? 0 : $-[0] - 30;
        (my $s = substr($text, $at, $+[0] - $at + 30)) =~ s/[^\x20-\x7e\x{3000}-\x{9FFF}]/ /g;
        print((split m{/}, $file)[-1], ": $s\n");
        exit 0;
      }
    }' "$@"
}

# "<machine> <subsystem>" of a Windows program, in hex and decimal: "8664 2" is x64 with a window (not a console).
pe_kind() {
  perl -e '
    open my $f, "<:raw", $ARGV[0] or exit 1;
    my $d = do { local $/; <$f> };
    exit 1 unless substr($d, 0, 2) eq "MZ" && length($d) > 0x40;
    my $o = unpack "V", substr($d, 0x3C, 4);
    exit 1 unless length($d) >= $o + 24 + 70 && substr($d, $o, 4) eq "PE\0\0";
    printf "%04x %d\n", unpack("v", substr($d, $o + 4, 2)), unpack("v", substr($d, $o + 24 + 68, 2));' "$1"
}

# A self-contained build names the runtime it carries in its runtimeconfig.json and has the runtime's host beside it.
self_contained() {
  local folder="$1" lib
  shift
  perl -0777 -ne 'exit(/"includedFrameworks"\s*:\s*\[[^\]]*"Microsoft\.NETCore\.App"/ ? 0 : 1)' \
    "$folder/Mindweave.runtimeconfig.json" 2>/dev/null || return 1
  for lib in "$@"; do [[ -f "$folder/$lib" ]] || return 1; done
}

publish() {
  local src="$1" rid="$2" out="$3" sha="$4" log="$ROOT/artifacts/release/publish-$2.log"
  note "building $(git -C "$ROOT" log -1 --format='%h %s' "$sha") for $rid ..."
  # The channel is passed even though Release defaults to it: an environment variable of that name would win otherwise.
  # No compiler server and no MSBuild node outlives the build.
  if ! MSBUILDDISABLENODEREUSE=1 dotnet publish "$src/src/Mindweave.Desktop" -c Release -r "$rid" --self-contained -m:4 \
      -p:UseSharedCompilation=false -p:MindweaveChannel="$CHANNEL" -p:SourceRevisionId="$sha" \
      -p:MindweaveCommitDate="$(git -C "$ROOT" log -1 --format=%cs "$sha")" -o "$out" -nologo -v quiet >"$log" 2>&1; then
    tail -30 "$log" >&2
    die "build for $rid failed (log: $log)"
  fi
  rm -f "$log"
  stamped_with "$out/Mindweave.dll" "$CHANNEL" || die "the $rid build is not stamped with channel $CHANNEL; refusing"
}

# Signs the bundle with the identity given (a certificate's fingerprint, or - for ad hoc), from the keychain given.
sign_release() {
  local bundle="$1" identity="$2" keychain="${3:-}" log
  new_temp_dir sign
  log="$TEMP_DIR/codesign.log"
  local from=()
  [[ -z "$keychain" ]] || from=(--keychain "$keychain")
  # --deep signs the libraries in Contents/MacOS first. No hardened runtime: .NET needs its JIT, and nothing is notarized.
  if codesign --force --deep --sign "$identity" ${from[@]+"${from[@]}"} "$bundle" >"$log" 2>&1 \
      && codesign --verify --deep --strict "$bundle" >>"$log" 2>&1; then
    return 0
  fi
  cat "$log" >&2
  die "signing failed"
}

cmd_build() {
  local given="" unsigned=""
  while (( $# )); do
    case "$1" in
      --version) [[ $# -ge 2 ]] || die "--version needs a version"; given="$2"; shift ;;
      --version=*) given="${1#--version=}" ;;
      --unsigned) unsigned=1 ;;
      *) die "unknown argument $1" ;;
    esac
    shift
  done

  local version sha out fp=""
  version="$(props_version)"
  [[ "$version" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]] || die "cannot read the version from Directory.Build.props (found '$version')"
  [[ -z "$(git -C "$ROOT" status --porcelain)" ]] || die "the working tree is not clean; commit or remove the changes first (git status)"
  sha="$(git -C "$ROOT" rev-parse HEAD)"
  if [[ -n "$given" && -z "$unsigned" ]]; then
    die "--version is for a trial (--unsigned) only: a release is built from the commit tagged v$version"
  elif [[ -n "$given" ]]; then
    [[ "$given" == "$version" ]] || die "--version $given does not match Directory.Build.props ($version)"
  elif ! git -C "$ROOT" tag --points-at HEAD | grep -qx "v$version"; then
    [[ -z "$unsigned" ]] \
      || die "HEAD ($(git -C "$ROOT" rev-parse --short HEAD)) is not tagged v$version; pass --version $version to try it untagged"
    die "HEAD ($(git -C "$ROOT" rev-parse --short HEAD)) is not tagged v$version; a release is built only from that commit"
  fi
  if [[ -z "$unsigned" ]]; then
    fp="$(recorded_fingerprint)"
    if [[ -z "$fp" ]] || ! keychain_fingerprints | grep -qx "$fp"; then
      setup_text "$fp" >&2
      exit 1
    fi
  fi
  for tool in dotnet codesign ditto shasum zip perl plutil; do
    command -v "$tool" >/dev/null || die "$tool is not installed"
  done

  out="$(out_dir "$version" "$unsigned")"
  rm -rf "${out:?}"
  mkdir -p "$out"
  local work src
  new_temp_dir build
  work="$TEMP_DIR"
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
  if [[ -n "$unsigned" ]]; then
    sign_release "$app" -
  else
    # By fingerprint, not by name: another certificate of the same name is never used.
    sign_release "$app" "$fp" "$SIGNING_KEYCHAIN"
  fi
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

To upload, as a draft that you then read and publish on GitHub (not run by this script), write the release notes
into $out/release-notes.md, then:

  gh release create v$version --draft --verify-tag --title "Mindweave $version" --notes-file "$out/release-notes.md" \\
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
  new_temp_dir check
  tmp="$TEMP_DIR"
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
  local app="$tmp/mac/Mindweave.app" plist="$tmp/mac/Mindweave.app/Contents/Info.plist" key want got commit tagged=""
  plutil -lint -s "$plist" || fail "Info.plist is invalid"
  for pair in "CFBundleIdentifier=$BUNDLE_ID" "CFBundleName=Mindweave" "CFBundleDisplayName=Mindweave" \
      "CFBundleExecutable=Mindweave" "CFBundleShortVersionString=$version" "CFBundleVersion=$version" \
      "LSMinimumSystemVersion=$MIN_MACOS" "CFBundleIconFile=Mindweave"; do
    key="${pair%%=*}"; want="${pair#*=}"
    got="$(/usr/libexec/PlistBuddy -c "Print :$key" "$plist" 2>/dev/null || true)"
    [[ "$got" == "$want" ]] || fail "Info.plist $key is '$got', not '$want'"
  done
  commit="$(/usr/libexec/PlistBuddy -c "Print :MindweaveCommit" "$plist" 2>/dev/null || true)"
  [[ "$commit" =~ ^[0-9a-f]{40}$ ]] || fail "Info.plist MindweaveCommit is '$commit', not a commit"
  if [[ -z "$unsigned" ]]; then
    # A release holds exactly the tagged commit, so files named for a version never carry another commit.
    tagged="$(git -C "$ROOT" rev-parse -q --verify "refs/tags/v$version^{commit}" 2>/dev/null)" || fail "there is no tag v$version"
    [[ "$commit" == "$tagged" ]] || fail "the app holds commit ${commit:0:7}, not ${tagged:0:7}, the commit tagged v$version"
  fi
  ! grep -qiE "$DEV_NAMES|<string>dev</string>|LSEnvironment" "$plist" || fail "Info.plist names a development build or channel"
  ok "Info.plist: $BUNDLE_ID, version $version, macOS $MIN_MACOS or later, commit ${commit:0:7}${tagged:+ (tagged v$version)}"
  local macos="$app/Contents/MacOS"
  [[ -x "$macos/Mindweave" ]] || fail "Contents/MacOS/Mindweave is missing or not executable"
  [[ -f "$app/Contents/Resources/Mindweave.icns" ]] || fail "the icon is missing"
  lipo -archs "$macos/Mindweave" 2>/dev/null | grep -qx arm64 || fail "the executable is not arm64 only"
  stamped_with "$macos/Mindweave.dll" "$CHANNEL" || fail "the macOS build is not on channel $CHANNEL"
  self_contained "$macos" libhostfxr.dylib libhostpolicy.dylib libcoreclr.dylib || fail "the macOS build does not carry its .NET runtime"
  ok "Mindweave.app: arm64 executable, icon, channel $CHANNEL, its own .NET runtime"
  codesign --verify --deep --strict "$app" 2>"$tmp/codesign.log" || { cat "$tmp/codesign.log" >&2; fail "codesign --verify --deep --strict"; }
  local signer
  signer="$(codesign -dvv "$app" 2>&1 | sed -n 's/^Authority=//p' | sed -n 1p)"
  if [[ -n "$unsigned" ]]; then
    [[ -z "$signer" ]] || fail "a trial build is signed by '$signer', expected ad hoc"
    ok "signature valid (ad hoc: NOT FOR RELEASE)"
  else
    [[ "$signer" == "$SIGNING_NAME" ]] || fail "signed by '${signer:-ad hoc}', not \"$SIGNING_NAME\""
    local recorded actual
    recorded="$(recorded_fingerprint)"
    [[ -n "$recorded" ]] || fail "no release certificate is recorded in scripts/release-signing.sha1"
    { codesign -d --extract-certificates="$tmp/cert" "$app" >/dev/null 2>&1 && [[ -f "$tmp/cert0" ]]; } \
      || fail "cannot read the signing certificate"
    actual="$(shasum -a 1 <"$tmp/cert0" | awk '{ print toupper($1) }')"
    [[ "$actual" == "$recorded" ]] || fail "signed with certificate $actual, not the recorded $recorded"
    ok "signature valid, by \"$SIGNING_NAME\", the recorded certificate"
  fi

  # Windows
  unzip -q "$out/$win" -d "$tmp/win"
  [[ "$(ls -A "$tmp/win")" == "$WINDOWS_FOLDER" ]] || fail "$win does not hold exactly one folder $WINDOWS_FOLDER"
  local windows="$tmp/win/$WINDOWS_FOLDER"
  [[ -f "$windows/Mindweave.exe" ]] || fail "Mindweave.exe is missing"
  got="$(pe_kind "$windows/Mindweave.exe" || true)"
  [[ "$got" == "8664 2" ]] || fail "Mindweave.exe is not an x64 Windows program with a window (machine, subsystem: '${got:-not a program}')"
  stamped_with "$windows/Mindweave.dll" "$CHANNEL" || fail "the Windows build is not on channel $CHANNEL"
  self_contained "$windows" hostfxr.dll hostpolicy.dll coreclr.dll || fail "the Windows build does not carry its .NET runtime"
  ok "$WINDOWS_FOLDER/Mindweave.exe: x64 with a window, channel $CHANNEL, its own .NET runtime"

  # Text files in both (configuration, licences), and the strings in Mindweave's own libraries (the UI text).
  local marked
  marked="$(grep -rIl -i -E "$DEV_NAMES" "$tmp/mac" "$tmp/win" | sed "s|^$tmp/||" || true)"
  [[ -z "$marked" ]] || fail "development or channel names in: $(echo "$marked" | head -3 | tr '\n' ' ')"
  marked="$(library_dev_names "$macos"/Mindweave*.dll "$windows"/Mindweave*.dll)"
  [[ -z "$marked" ]] || fail "development names in the strings of $marked"
  ok "no development or channel names in the text files or in Mindweave's libraries"
  echo "release: check passed"
}

record_fingerprint() {
  printf '%s\n' "# SHA-1 fingerprint of the certificate \"$SIGNING_NAME\" that releases are signed with (scripts/release.sh)." \
    "# Public. The release check requires it. Never replace it while a backup of the key exists." "$1" >"$FINGERPRINT_FILE"
  note "recorded its fingerprint $1 in scripts/release-signing.sha1; commit that file before building"
}

# Creates the release code-signing certificate, once, after saying what it is and how to remove it, and records its
# fingerprint. Once a fingerprint is recorded it never makes another key: a release signed with a new one would be a
# new application for every user.
cmd_signing() {
  local remove="security delete-identity -c \"$SIGNING_NAME\" \"$SIGNING_KEYCHAIN\"" fp found
  fp="$(recorded_fingerprint)"
  found="$(keychain_fingerprints)"
  if [[ -n "$fp" ]]; then
    if grep -qx "$fp" <<<"$found"; then
      note "the recorded certificate \"$SIGNING_NAME\" ($fp) is in $SIGNING_KEYCHAIN; nothing to do"
      return 0
    fi
    setup_text "$fp" >&2
    echo >&2
    die "nothing created. Only if every backup of the key is lost for good: remove scripts/release-signing.sha1, commit, and run this again; every user then gives Mindweave its permissions again"
  fi
  if [[ -n "$found" ]]; then
    [[ "$(wc -l <<<"$found" | tr -d ' ')" == 1 ]] \
      || die "$SIGNING_KEYCHAIN holds more than one \"$SIGNING_NAME\"; remove the ones never used (Keychain Access), then run this again"
    note "the certificate \"$SIGNING_NAME\" is already in $SIGNING_KEYCHAIN"
    record_fingerprint "$found"
    return 0
  fi
  cat <<TEXT
This creates, once, in $SIGNING_KEYCHAIN:
  a private key and a self-signed certificate named "$SIGNING_NAME",
  usable for code signing only, valid for 10 years,
and writes its SHA-1 fingerprint (public) to scripts/release-signing.sha1, to be committed.

scripts/release.sh build then signs the released Mindweave.app with it, so macOS treats every release as the same
application and users keep the Accessibility permission across updates. It is trusted for nothing else, and nothing
is sent anywhere.

Keep it: a release signed with another certificate counts as a new application, and every user is asked again.
Back it up from Keychain Access (File > Export Items, the certificate with its key) to a place only you can reach.

If macOS asks whether codesign may use the key, choose "Always Allow".

To remove it later:
  $remove

TEXT
  local answer
  read -r -p "Create it? [y/N] " answer || true
  [[ "$answer" == [yY] ]] || die "nothing created"

  local tmp pass made
  # The key exists outside the keychain only in this folder, and only until the import.
  new_temp_dir signing
  tmp="$TEMP_DIR"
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
  made="$(/usr/bin/openssl x509 -in "$tmp/cert.pem" -noout -fingerprint -sha1 | sed 's/.*=//; s/://g' | tr '[:lower:]' '[:upper:]')"
  # -T lets codesign use the key without asking each time.
  security import "$tmp/identity.p12" -k "$SIGNING_KEYCHAIN" -f pkcs12 -P "$pass" -T /usr/bin/codesign >/dev/null \
    || die "could not add the certificate to $SIGNING_KEYCHAIN; nothing created"
  rm -rf "$tmp"
  keychain_fingerprints | grep -qx "$made" || die "the certificate was added, but codesign cannot find it; remove it with: $remove"
  note "created \"$SIGNING_NAME\" in $SIGNING_KEYCHAIN"
  record_fingerprint "$made"
}

case "${1:-}" in
  build) shift; cmd_build "$@" ;;
  check) shift; cmd_check "$@" ;;
  signing) shift; [[ $# -eq 0 ]] || die "signing takes no arguments"; cmd_signing ;;
  *) sed -n '2,6p' "$0"; exit 64 ;;
esac
