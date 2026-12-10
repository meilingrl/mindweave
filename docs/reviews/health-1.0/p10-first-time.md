# P10: A first-time user on a clean machine

The promise: a person who is not the owner installs a Release build on a clean macOS or Windows machine, in either language, adds a first key and gets a first answer; nothing depends on the owner's setup and nothing of development shows.

Two findings, by harm. Nothing was built or run: every path is read from the code at commit 0bb7a90 (0.9.0). One check was made with read-only git: the commit's archive was unpacked into a scratch folder outside the repository and the package script's own search was run on it (P10-2). Every claim about Windows is read from code. The claims about what macOS shows for a permission are read from code and from the notes in `scripts/daily.sh`; they were not seen on screen.

The core of the promise holds as far as reading can tell: on both systems a Release build opens its own data folder and its own key store name, the guide saves a first connection, and the first chat model saved becomes the current one. The two findings sit at the edges: what a macOS user has after following the run guide, and the guard that keeps development records out of the source package.

This file avoids writing the daily channel's name and the old track names as text, because this batch's folder is itself in the source package today (see P10-2).

## What I read

Whole files:

- Start: `src/Mindweave.Desktop/Program.cs`, `App.axaml.cs`, `AppHost.cs`, `BuildStamp.cs`, `InterfaceFonts.cs`, `app.manifest`, `Mindweave.Desktop.csproj`; `Services/AppStartup.cs`, `Services/QuotingShortcut.cs`; `src/Mindweave.Application/Startup/StartupCoordinator.cs`, `AppEnvironment.cs`.
- Channels and identity: `Directory.Build.props`, `src/Mindweave.Infrastructure/Hosting/AppPaths.cs`, `SingleInstance.cs`, `SessionHttpClients.cs`; `Infrastructure/Credentials/CredentialStores.cs`, `MacKeychainCredentialStore.cs`; `Application/Diagnostics/Installation.cs`.
- The guide and the first key: `ViewModels/OnboardingViewModel.cs`, `Views/OnboardingView.axaml`, `Views/Pages/ModelSettingsForm.axaml`, `ViewModels/Pages/ModelSettingsViewModel.cs`, `ProviderPresets.cs`, `Text/UiText.Onboarding.cs`, `Application/Preferences/OnboardingProgress.cs`, `ToolSettings.cs`.
- Languages: `Application/Languages/CurrentLanguage.cs`, `Bilingual.cs`, `Infrastructure/Languages/FileLanguageChoice.cs`, `Text/UiText.Formatting.cs`.
- Quoting from outside and its permissions: `Views/Quotes/OutsideQuoting.cs`, `Infrastructure/Platform/GlobalShortcuts.cs`, `LoginItems.cs`, `WindowsLoginItem.cs`, `Application/Quotes/ILoginItem.cs`.
- Packaging and documents: `scripts/package-source.sh`, `.gitattributes`, `README.md`, `STATUS.md`, `docs/design/run-guide.md`, `nuget.config`, `global.json`; D-057, D-058 and D-066 in `docs/design/decisions.md`.

In part: `ModelSettingsService.cs` (`SaveAsync`), `SqliteModelSettingsStore.cs` (the current model), `ModelCapabilityPresets.cs` (`Suggest`), `SelectionReaders.cs` (the macOS reader's permission and `Read`), `MacNative.cs` (trust, login item), `ScreenPictures.cs` (the permission calls), `WindowsCredentialStore.cs` (read, write, list), `WebSearchSettings.cs` (its contract), `AiHttp.cs` (`SendAsync`), `CompositionRoot.cs` (`BuildRoot`), `SettingsHomeViewModel.cs` (the version line), `Text/UiText.Quotes.cs` (the permission and login texts), `scripts/daily.sh` (its header, `build_release`, `info_plist`, `sign_bundle`), `.github/workflows/ci.yml` (its build and test steps).

Tests: `ReleaseChannelTests`, `LoginItemTests`, the two `RealDataRoots` tests of `SummaryNetworkShots`, the names of `OnboardingTests`, and where tests call `AppPaths.Resolve`, `CredentialStores.ForPlatform`, `LoginItems.ForPlatform` and `GlobalShortcuts.ForPlatform`. `DocsRulesTests` for what it checks of `.gitattributes`.

The trail led out of the list twice: into `scripts/daily.sh`, to see what a macOS application bundle gets that a plain build does not, and into `docs/reviews/perf-20261207` and one test file, which the package check trips on.

## What I tried and found sound

- **A Release build never opens the owner's or a developer's data.** The channel is stamped at build time (`Directory.Build.props:21-22`): `release` for a Release build, `dev` for every other. Only `scripts/daily.sh` stamps the daily channel, and it checks the stamp in the built file (`:152-153`). The data folder, the lock, the pipe name and the key store name all come from the channel or the data folder (`AppPaths.cs:43-57`, `SingleInstance.cs:44-48`, `CredentialStores.cs:20-34`). No environment variable changes the channel. A missing stamp stops the start with a window that says so (`AppPaths.cs:60-66`, `Program.cs:62-67`).
- **Nothing of development in the interface of a Release build.** The version line is the name and the version only (`SettingsHomeViewModel.cs:102-115`, `ReleaseChannelTests`). The source holds no owner name, home path, machine name or track name (searched `src/`). There is no debug-only code and no hidden switch: the only environment variable read is `MINDWEAVE_DATA_DIR`.
- **The first start.** The language file is read before any text; with none, English (`Program.cs:12`, `:25`). The guide's first step offers both languages and carries a typed key across the switch (`OnboardingViewModel.cs:156-171`, `ModelSettingsViewModel.cs:153-188`). A start that fails before the window opens shows its own window. Anything a start step throws lands on the recovery page (`AppStartup.cs:189-216`).
- **The first key.** The guide uses the settings page's own form and service. A service off this computer needs a key; a local one does not (`ModelSettingsService.cs:355-367`). The key goes to the system's store under a new reference; a locked or silent store ends as a readable message within 30 seconds (`CredentialStores.cs:88-139`). The first chat model saved becomes the current model (`SqliteModelSettingsStore.cs:126-131`), so the question after the guide has a model. With "Set up later", the new exploration says no model is connected.
- **I tried to break the first save:** an empty model name, an empty key, a model the presets do not know (tools and images stay off, the answer still runs), an embedding model (the kind choice is hidden in the guide, so it is always a chat model), a language switch with the form half filled. Each is refused with a reason or works.
- **Second start.** The lock is a file opened exclusively; the pipe name is 37 characters, well inside the macOS socket path limit with the user's temporary folder.
- **Dates and numbers** in both languages are written with a fixed culture, not the machine's regional format (`UiText.Formatting.cs:19-25`).
- **Tests do not touch a real user's data.** The tests that reach the real key store use throw-away names; the one test tool that can open a real database refuses the real data folders.
- **Windows, read from code.** `dotnet publish … -r win-x64 --self-contained` gives a folder that needs no .NET install; start at sign-in writes one value under the user's `Run` key named "Mindweave" for a release build (`WindowsLoginItem.cs:32`); a key longer than Credential Manager holds is refused with its size.
- **The build needs nothing of the owner's.** Packages come from nuget.org only. Without git, the commit date step fails quietly and the build shows only its version (`Mindweave.Desktop.csproj:32-51`).

## P10-1: On macOS the only route for another person is a terminal run, and the app's permission and login texts assume an installed application

D-066 is known and not questioned here: 1.0.0 has no notarized macOS build, and other people install through GitHub. This finding is what that route does to the person who takes it.

**What the user does.** Clones the repository on a clean Mac, installs the .NET SDK and follows the run guide: `dotnet run --project src/Mindweave.Desktop -c Release` (`docs/design/run-guide.md:25-29`). The run guide has a "Windows release" section (`:41-49`) and none for macOS. The guide, the first key and the first answer work. Then the user presses ⌃⌥Q in another application to quote selected text, or opens Settings to let Mindweave start at login.

**What goes wrong.**

1. The box says "Allow Mindweave to read selected text" and tells the user to allow Mindweave in System Settings (`src/Mindweave.Desktop/Text/UiText.Quotes.cs:64-67`), then "Turn on Mindweave in the list" (`:70-72`). The process is not an application bundle and was started by the terminal. macOS asks for, and lists, the program that started it: the terminal. No entry named Mindweave appears. A user who works this out and allows the terminal has given the Accessibility right to every command run in that terminal. The same holds for the screen picture: "Turn on Mindweave in the list … quit Mindweave from the menu bar and open it again" (`:56-61`).
2. Once the explanation has been answered, the shortcut goes straight to the rectangle (`src/Mindweave.Desktop/Views/Quotes/OutsideQuoting.cs:206-216`, `:219-224`), which asks for the second permission in the same way. A user who allowed nothing ends on a second box naming a list entry that does not exist.
3. Settings say "Only an installed Mindweave can start at login" (`UiText.Quotes.cs:159-161`). The code is right: only a bundle can (`src/Mindweave.Infrastructure/Platform/MacNative.cs:260-271`, `LoginItems.cs:28-31`). But no command in the repository gives this user an installed Mindweave.
4. Mindweave stays running when its window closes (`src/Mindweave.Desktop/App.axaml.cs:90-98`), but it lives inside the terminal session: closing that terminal window ends it without the exit steps, and a running answer is marked interrupted at the next start.

**The path.**

- The only code that makes a macOS application bundle is `scripts/daily.sh`: `info_plist` (`:170-197`), `install_bundle` (`:202-237`) and `sign_bundle` (`:247-265`). Its own comment says why the bundle is signed whole: otherwise "macOS then cannot list it for a permission such as Accessibility" (`:243-246`).
- That script is the owner's tooling: it stamps the daily channel (`:45`), installs to the owner's `~/Applications`, takes only commits merged into `main`, and is left out of the source package (`.gitattributes:26`). The icon file is copied next to the executable "so that whatever makes a macOS bundle (scripts/daily.sh) can put it into Resources" (`src/Mindweave.Desktop/Mindweave.Desktop.csproj:57-62`): nothing else uses it.
- The permission is asked with `AXIsProcessTrustedWithOptions` and read with `AXIsProcessTrusted` (`MacNative.cs:117`, `:135`; `SelectionReaders.cs:83-88`, `:107-111`), and for the screen with `CGRequestScreenCaptureAccess` (`ScreenPictures.cs:57-62`). The texts name "Mindweave" as the list entry in both languages.
- D-058 already says: "Reconsider if Mindweave is distributed to others: that needs an Apple Developer ID" (`docs/design/decisions.md:394`). A Developer ID is needed for a build people download. It is not needed for a bundle a person builds on their own Mac: the ad hoc signing `sign_bundle` falls back to (`scripts/daily.sh:248`) is enough for macOS to list it by name.
- Tests: `LoginItemTests.A_test_run_is_not_an_application_bundle` pins that a plain run cannot start at login. No test or script builds a bundle on the `release` channel.

**How bad.** The first key and the first answer are not touched. What breaks is the part of the promise that says nothing depends on the owner's setup: on macOS, quoting from outside, start at login and an application that outlives a terminal exist only for the bundle the owner's script makes. The app's own texts send the other user to a list entry that is not there. Windows has no such gap: the published folder is the installed application (read from code).

**Not verified.** Which name macOS shows for a process started with `dotnet run` was not seen on screen; it follows from how macOS assigns such a permission to the program that started the process, and from the script's comment. To try: on a Mac account that has never run Mindweave, start it as the run guide says, press ⌃⌥Q in Safari with text selected, press "Continue…", and read the name in the system's prompt and in the Accessibility list.

## P10-2: The source package cannot be made at this commit, and nothing runs the check that would have said so

**What the user does.** The owner, preparing what other people get, runs `scripts/package-source.sh` at 0.9.0 (the run guide names it under "Source package", `docs/design/run-guide.md:51-57`).

**What goes wrong.** The script prints "FAIL development-line names in packaged files", lists two files, writes no package and exits 1. The check has been red since 2026-12-07 and nobody saw it, because no test, no CI step and no mode of `scripts/test.sh` runs the script. The last record that it passed is far back in `docs/changes.md` (`:959`).

**The path.**

- The check: every packaged file is searched, ignoring case, for the daily channel's name and the old track names (`scripts/package-source.sh:60-65`); a hit sets `fail=1`, and the package keeps its name only when no check failed (`:81-86`, `:92`).
- Hit 1: `docs/reviews/perf-20261207/README.md:103` links to the folder of the 2026-11-12 health batch, whose name starts with the daily channel's name. Added by d092ac1 (2026-12-07).
- Hit 2: `tests/Mindweave.Infrastructure.Tests/Performance/HealthRowMeasurements.cs:12` names the same folder in a comment. Added by 096251c (2026-12-07).
- Neither path is left out by `.gitattributes`: it excludes the batches whose own folder names carry the channel name, `run-eval-*` and `health-0.7` (`:13-15`), not `perf-20261207` and not test code.
- No guard: `grep` for `package-source` finds it only in the run guide and `docs/changes.md`. `DocsRulesTests` checks that `.gitattributes` names no path that is gone (`tests/Mindweave.Architecture.Tests/DocsRulesTests.cs:86-92`); it does not run the package checks.
- The same class, not yet failing: the review batches added after the last pass are all in the package (`agent-tuning-20261207`, `perf-20261207`, `reply-quality-20261127`, `cache-stable-start-20261127`, `page-passages-20261128`), and so is this batch: `docs/reviews/health-1.0/` has no line beside `health-0.7`. The header of `.gitattributes` says such records "stay out of it" (`:5-6`). The script's list of development records (`:53`) knows only the old batch names, so it cannot see new ones. Any file of this batch that writes the daily channel's name becomes a third hit.

**What I did to check.** `git archive --prefix=mindweave/ HEAD` unpacked into a scratch folder outside the repository, then the script's own search (`grep -rIl -i -E` with the pattern of line 60) on it: it lists exactly the two files above. The other checks pass on the same tree: 1,536 files, a zip of 5.2 MB against the 10 MB limit, no build output or data files, the five required files present. The script itself was not run, since it writes into the repository.

**How bad.** Nobody outside sees a wrong package: the script refuses, so the failure is safe. The harm is to "nothing of development shows" as a promise that is checked: its one automatic guard runs only by hand, has failed for every commit since 2026-12-07, and its exclusion list has not followed the review batches added since. At 1.0.0 the owner meets this at the last step, or skips the script and ships the tree as it is.

## Not looked at

- **A rebuilt macOS build and the Keychain.** A build made on the user's Mac is not signed with a stable certificate. After the user pulls a later version and builds again, macOS may ask for the login password before the new build may read the key the old build saved, once per item, while the app waits at most 30 seconds (`CredentialStores.cs:14`). This is after the first answer, so outside this promise, and it cannot be settled by reading. The owner's daily build does not show it: it is signed with the local certificate (D-058). It belongs to the first update a 1.0.0 user makes.
- How an unbundled build looks in the Dock and the menu bar (name, icon). Not judged from code.
- A build from a tree without `.git` under Release (`ContinuousIntegrationBuild`): read, not built.
- Windows on real hardware: SmartScreen, the notification-area item hidden by default, a Windows display language other than Chinese or English. STATUS.md tracks the Windows Release trial and the bilingual product on Windows.
- A proxy on the clean machine: the clients use the system's default; not tried.
- Real services: whether each preset's address and the model names in the capability rules are still right on the day of 1.0.0.
- The .NET SDK a new user installs: `global.json` allows only newer patches of 10.0.4xx; STATUS.md already lists raising it before the tag.
