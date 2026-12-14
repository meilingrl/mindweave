# Run guide

How to build, run and test Mindweave. To install a release instead, see [Installing Mindweave](../install.md). How to use the app is in the [user guide](../user-guide.md).

## Requirements

- .NET SDK 10.0.405 or a later 10.0.4xx patch (`global.json` names 10.0.405 and allows only newer patches of the same band; packages come from nuget.org only, `nuget.config`). macOS (Apple silicon or Intel) or Windows 11 x64.
- To ask questions: the URL, model name and API key of a service that speaks Chat Completions, Messages or Responses (for example DeepSeek), or a model server on this computer, such as Ollama, which needs no key. Without one, the app still opens and existing content can be browsed; only asking questions does not work.

## Build and test

```bash
dotnet test Mindweave.slnx -c Release
```

The full suite takes several minutes; the Infrastructure tests alone take about two on a Mac. In the repository, `scripts/test.sh` runs the tests at the size the moment needs (its header lists the modes). Some tests must be turned on explicitly:

| Switch | What it turns on |
| --- | --- |
| `scripts/real-api.sh test` | Tests against real services (macOS only, key stored in the Keychain) |
| `MINDWEAVE_CREDENTIAL_TESTS=1` | Tests that write to the real system credential store |
| `scripts/perf.sh` | The full-scale performance benchmark |
| `MINDWEAVE_SCREENSHOT_DIR=<folder>` with `--filter Category=Gallery` | The screenshot gallery of every page; `MINDWEAVE_GALLERY_THEME=Dark` renders it in the dark theme |

## Run

```bash
dotnet run --project src/Mindweave.Desktop -c Release
```

- **Data directory**: release builds (`dotnet publish`, and runs with `-c Release`) use the channel `release`: on macOS `~/Library/Application Support/Mindweave/release/`, on Windows `%LOCALAPPDATA%\Mindweave\release\`. All other builds (the default Debug runs and previews) use the channel `dev`; tests each use their own temporary data directory, unaffected by the channel. The `dev` data is in the sibling `dev/` directory, so development runs never open or upgrade the release build's data. The channel also determines the single-instance identity and the system credential entry (`Mindweave.release`/`Mindweave.dev`), so the API key is entered once for each. At the bottom of the settings page, release builds show only the name and version number; other channels also state the build's commit, its date and the channel. For a trial you can also point to another directory:

  ```bash
  MINDWEAVE_DATA_DIR=/tmp/mw-try dotnet run --project src/Mindweave.Desktop -c Release
  ```

- **First launch**: a short guide explains the product, connects a model (service URL, model and API key; this can be left for later) and creates the first workspace. The key is stored only in the system credential store (macOS Keychain, Windows Credential Manager); the database holds only a reference. When the credential service is unavailable, asking fails with a clear error; the key is never stored in plain text instead.
- **Upgrades**: before the database version is upgraded, the database is backed up automatically to `backups/` under the data directory, keeping at most 5 such copies; backups made before a deletion or a restore are kept until the user deletes them. Backups are listed, restored and deleted in Settings › Data and workspaces › Data and storage. If an upgrade fails, the app shows a recovery page; it never overwrites the data with a backup automatically.
- **Only one instance at a time**: a second launch brings the already open window to the front.
- **Not an installed app on macOS**: a run from source is not an application bundle, so it cannot start at login, and Settings › Quoting says so. To install Mindweave, use a download ([Installing Mindweave](../install.md)).

## A Windows build of your own

The downloads are made by `scripts/release.sh` (below). To build the Windows app yourself, on Windows:

```bash
dotnet publish src/Mindweave.Desktop -c Release -r win-x64 --self-contained -o publish/win-x64
```

The output is a folder with its own runtime. Run `Mindweave.exe` in it directly; no separate .NET install is needed.

## Release downloads

The files on the GitHub Releases page are made on a Mac, from a clean tree whose commit carries the tag `v<version>`:

```bash
scripts/release.sh signing   # once: the certificate the macOS app is signed with; commit the file it writes
scripts/release.sh build     # both builds, then the check
```

It writes to `artifacts/release/<version>/`:

| File | What it is |
| --- | --- |
| `Mindweave-<version>-macos-arm64.zip` | `Mindweave.app` for Apple silicon, macOS 15 or later (the oldest Microsoft supports for .NET 10); signed with the self-signed certificate "Mindweave Release Signing", not notarized. |
| `Mindweave-<version>-windows-x64.zip` | A folder `Mindweave` holding `Mindweave.exe` for Windows 11 x64; not signed. Windows 10 is not tested |
| `SHA256SUMS.txt` | The SHA-256 checksum of each zip |

Both builds are self-contained, on the channel `release`. The bundle id is `io.github.meilingrl.mindweave`; it never changes, because macOS ties permissions and the login item to it. Keep the signing certificate and back it up: a release signed with another one counts as a new application, and macOS asks every user for its permissions again. `signing` records the certificate's SHA-1 fingerprint in `scripts/release-signing.sha1`; `build` signs only with that certificate, `check` compares the one in the app with it, and `signing` never makes a second key while a fingerprint is recorded. Saved keys may still be asked for once after an update: without an Apple team ID, macOS may tie a keychain item to one build. This is not verified. There is no Linux build: Mindweave stores API keys only in a system key store, and none is supported on Linux.

The macOS signature of the .NET libraries is kept in extended attributes, so unpack the zip with Finder or `ditto -x -k`; `unzip` drops them and the app no longer verifies. `scripts/release.sh check` unpacks both zips again and checks the Info.plist, that the app holds the commit tagged `v<version>`, the signature and its certificate, the channel, that both builds carry their own .NET runtime, that the Windows program is x64 with a window, that no development names are in file names, text files or Mindweave's UI text, and the checksums. The build prints the `gh release create … --draft` command for the upload and does not run it. `build --unsigned` tries the script without the certificate, from any commit (an untagged one with `--version <version>`): the app is signed ad hoc and every file is named as not for release.

If `gh` times out uploading a large zip (HTTP 408, "Upload body timed out due to inactivity"), as it can behind a local proxy, upload that file with curl over HTTP/1.1 instead:

```bash
curl --http1.1 -H "Authorization: Bearer $(gh auth token)" -H "Content-Type: application/zip" \
  --data-binary @Mindweave-<version>-macos-arm64.zip \
  "https://uploads.github.com/repos/<owner>/<repo>/releases/<release id>/assets?name=Mindweave-<version>-macos-arm64.zip"
```

## Source package

```bash
scripts/package-source.sh
```

It packages the committed files with `git archive`, so bin/obj and run data are not included. The script checks that the size is no more than 10 MB, that there are no build outputs or data files, that the required files are all present, and that no development records or development-line names are in it, and it lists the contents.

## Where to start in the docs

- Requirements and architecture: `docs/requirements.md`, `docs/architecture.md`.
- In the repository (mostly not in the source package): the design documents in `docs/design/`, the finished stage designs `s0-…` to `s7-…` in `docs/history/design/`, and the decisions in `docs/design/decisions.md`.
