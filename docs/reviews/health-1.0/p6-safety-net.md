# P6 The safety net works

Reviewed at `0bb7a90` (0.9.0) in the worktree `health-1.0`, by reading only. Nothing was built, run or started, and no mutation was tried: each finding names the change a later stage should make and says, from reading, why the net would stay green.

## The promise

The safety net works: the tests test what they claim, CI is green and means it, a Release build starts.

## What I read

Whole files:

- `.github/workflows/ci.yml`, `performance.yml`, `stress.yml`.
- `scripts/test.sh`, `test-shards.py`, `perf.sh`, `perf-baseline.py`, `package-source.sh`; the head and the test list of `script-checks.py`; the head of `third-party-notices.py`; the build part of `daily.sh` (lines 95 to 200) and the publish line of `windows.sh`.
- `tests/Mindweave.Testing`: `ManualTime`, `FakeChatClient`, `RequestScript`, `StubbornClient`, `MemoryCredentialStore`, `QuarantinedAttribute`, `TestWaits`, `PerfBudget`, `PerfCase`, `SubscriberFailureLog`.
- `tests/Mindweave.Architecture.Tests`: `LayeringTests`, `TypeUse`, `ViewModelBoundaryTests`, `SeamTests`, `CatchPolicyTests`, `InterfaceBoundaryTests`, `DocsRulesTests`, `ChangeLogRulesTests`, `TestWaitTests`, `ThirdPartyNoticesTests`, `SummaryNetworkKeyTests`.
- The desktop harness and what stands in for a start: `TestApp.cs`, `Support/DesktopHarness.cs`, `Support/UiWait.cs`, `CompositionTests.cs`, `ReleaseChannelTests.cs`, `StartupFailureTests.cs`, `ThirdPartyNoticesTests.cs`, `PinChinese.cs`.
- The start path of the product: `Program.cs`, `App.axaml.cs`, `CompositionRoot.cs`, `AppHost.cs` (to line 140), `Mindweave.Desktop.csproj`, `app.manifest`, `Directory.Build.props`, `InfrastructureServices.cs`, `AppPaths.cs`, `BuildStamp.cs`.
- Infrastructure tests on the trails I followed: `AppPathsTests`, `MigrationFingerprintTests`, `StoredNamesTests` (to line 80), `LocalServerProxyTests`, the `use-local-model` part of `Mindweave.TestHost/Program.cs`, the wiring of `Chat/ChatHarness.cs` (lines 470 to 570), `UnobservedFailures`.
- `docs/design/testing.md`, `docs/design/run-guide.md`, `STATUS.md`, `docs/reviews/health-0.7/README.md` and `p6-safety-net.md`, the two batches of 2026-12-08 named in the task.

Trails that led out of the list: the composition (`InfrastructureServices.cs`) and the MCP connector, from asking which real services no test builds; `THIRD-PARTY-NOTICES.txt`, from asking what a release for other people carries that only a test vouches for.

## What I tried and found sound

- **CI runs what the local suite runs.** The same four test projects, the same quarantine filter (`Category!=Quarantine` for `dotnet test`, `-trait- Category=Quarantine` for the shards), Release with warnings as errors, the format check, the script checks and the vulnerable-package check. A failed project, a failed shard or a shard ended by the hang watch fails the job (`ci.yml:119-141`, `test-shards.py:107-131`).
- **The shards cannot drop a class as the files stand.** Classes are listed from the built assembly. No desktop test sits in a nested class (searched), so every listed name is a name `-class` takes. An empty shard is not started. `--only` outside the range ends with an error.
- **The quarantine.** Nothing is quarantined. The attribute sets the trait both runners filter on.
- **P6-1 of health-0.7 is fixed as claimed.** `LayeringTests.Desktop_uses_infrastructure_only_in_the_composition_types` reads the compiled types through `TypeUse` (signatures, fields, locals, every token in the IL), and a sample proves it sees a relative name. Its limits are small: a constant from Infrastructure is copied into Desktop by the compiler and leaves no trace, and attribute arguments are not read.
- **P6-2 of health-0.7 is fixed as claimed.** `ManualTime.DueAfter` treats a negative wait as never (`ManualTime.cs:128-129`). The four timers in `src` are three one-shot timers with an infinite period and one periodic timer. A period of zero, which a real timer also treats as one-shot, would still fire again here; no code uses it.
- **Every promise finding of health-0.7 has a test that names it** (P1-1 to P6-2, 21 ids, searched in `tests` and `scripts`).
- **Released migrations cannot be edited unseen.** All 32 are fingerprinted; 31 are inline SQL. Only v3 calls code outside its block (`Redaction.Scrub`), and no database older than v3 leaves the owner's machine.
- **The harnesses build the app's own composition.** `DesktopHarness` and `ChatHarness` call `CompositionRoot.BuildRoot` and `AddMindweaveInfrastructure`, and replace only the model client, the key store, search, the page reader, embeddings and timing options. `UiWait` retries only "not there yet" failures and fails at its deadline with the last one, so it cannot pass on a condition that always throws. A subscriber that throws fails the test when the harness is disposed.
- **The local-model proxy fix (P3-5) is tested through the real model client**, in a child process with the proxy variables set (`LocalServerProxyTests`, `TestHost/Program.cs:156-190`). Finding P6-2 below is about the other two clients.
- **Skips and early returns.** Every `Assert.Skip*` and every early `return` on a platform or a variable is one of: a gallery, a real service, a performance case, the upgrade trial, a platform test that runs where its platform is. Every performance test file carries the `Performance` category, so `scripts/perf.sh` reaches it.
- **Tests that change the language** run in a collection with parallel running off, in both projects.
- **The source package.** The architecture tests that read documents the package leaves out return early there, and the build-stamp test skips without `.git`. From reading, the suite does not depend on an excluded file.
- **`SeamTests.Only_the_request_paths_read_credentials`** has no relative-name hole. Its reach is the text `ICredentialStore`: a service that takes `StoredKeys` or `KnownSecrets` (both public, both registered) gets key values without naming the store, as `DiagnosticPackageService` does today on purpose. I found no misuse, and the scrub tests of the diagnostic package cover that one reader, so this is not written as a finding.

## Not looked at

- Nothing was run: no suite, no CI run, no Release start. The state of the latest `ci` run on GitHub was not read.
- Test names against test bodies, beyond the files above and a scan of the 241 `Assert.All` calls for empty collections on key and secret paths (three read, none vacuous in a way a product break would hide).
- The fake model client against the three real adapters, event by event. health-0.7 did this; I read the fake only.
- `scripts/test-timings.py`, `mailbox.sh`, `mailbox.ps1`, `real-api.sh`, the rest of `daily.sh`, and the bodies of the script checks.
- The Windows-only system calls of quoting from outside: their tests use stand-ins on every machine (read from code). STATUS.md tracks the Windows checks.

## Findings

### P6-1: No test and no CI step starts the program, so a broken start stays green

**What the user does.** A person gets 1.0.0 from GitHub, builds it as the run guide says (`dotnet run --project src/Mindweave.Desktop -c Release`, or `dotnet publish … -r win-x64 --self-contained`) and starts it.

**What goes wrong.** The start can be broken while every test and both CI systems pass. The code that runs only in a real start has no test:

- `Program.Main` (`src/Mindweave.Desktop/Program.cs:15-75`): the channel, the stored language, the single-instance lock, the session, `UsePlatformDetect`, the desktop lifetime. No test calls it; the only test that touches `Program` calls `UseStoredLanguage`.
- `App.OnFrameworkInitializationCompleted` with a host (`App.axaml.cs:46-80`): it makes the main window, installs the exception guard, wires quitting and the second start, calls `StayRunning`, and posts `AppStartup.RunAsync` (line 76). No test constructs `App(AppHost)`: the tests' application is `AppBuilder.Configure<App>()` with the parameterless constructor (`tests/Mindweave.Desktop.Tests/TestApp.cs:25`), and the harness makes its own window and calls `AppStartup.RunAsync` itself (`Support/DesktopHarness.cs:107`, `:113-124`).
- The executable itself: `OutputType` `WinExe`, `app.manifest` and the self-contained publish. CI builds the solution in Release and runs tests against `Mindweave.dll` as a library (`ci.yml:106-141`); it never publishes and never starts `Mindweave` or `Mindweave.exe`. `scripts/test.sh full` does neither.

**The change a later stage should make.** Any one of these, then run `scripts/test.sh suite`:

1. Delete `App.axaml.cs:76` (the post of `AppStartup.RunAsync`). The real app then shows the start page for ever: the database is never opened. From reading, every test stays green, because each one starts through `DesktopHarness.StartAsync`.
2. Delete `App.axaml.cs:64` (`desktop.MainWindow = window`). The real app starts with no window. Same reason.
3. In `Program.Main`, throw before line 52. The real app shows only the startup failure window. No test runs `Main`.
4. Windows, read from code: make `src/Mindweave.Desktop/app.manifest` invalid. The compiler embeds the file as it is, and Windows refuses to load an executable with a bad manifest; the tests never load the executable.

`CompositionTests.Every_registered_service_resolves` is the nearest check, and it stops before all of this: it resolves services, through the harness.

**How bad.** This is the third clause of the promise, and nothing automated holds it. What holds it today is a person starting a published build: STATUS.md "Last verified" has the daily build at 0.7.12 (2026-12-05), a Windows hand test of a published build at 0.8.19 (2026-12-07), and the last "Release start" on Windows on 2026-11-16. No start of 0.9.0 is on record, and the mechanical check of this batch starts one build once, before the fixes that follow it. For the first version given to other people, a start that fails is the worst first impression and the cheapest thing to check: one CI step per system that publishes, starts the program on a temporary `MINDWEAVE_DATA_DIR`, waits for the main window or the first log line, and quits.

### P6-2: The fix that keeps local servers off a proxy is tested for the model client only; the MCP transport and the embedding client have no test (P3-5 of health-0.7, fix incomplete in the net)

**What the user does.** The user has `http_proxy` or `ALL_PROXY` set, as the owner's terminal has. They add a tool server at `http://127.0.0.1:…` with a secret header, which the form allows in plain http because the address is on this computer (`McpServerConfig.cs:127`). Or they choose a local embedding model for search by meaning.

**What goes wrong.** Today nothing: both connect directly. But only one of the three places that hold this rule is under test.

- The model client: `ChatCompletionsClient.CreateHandler` wraps the proxy in `LoopbackDirectProxy` (`ChatCompletionsClient.cs:29-38`), and `LocalServerProxyTests` proves it through the app's own wiring in a child process.
- The MCP transport has its own line: `UseProxy = !IsLoopback(url)` (`src/Mindweave.Infrastructure/Tools/Mcp/SdkMcpConnector.cs:155-161`). No test sets a proxy for it: the word "proxy" appears in no MCP test file, and `SdkMcpConnectorTests` connects to a fake server on this machine with no proxy variable set.
- The embedding client is given the same handler in the composition (`InfrastructureServices.cs:100-102`). `EmbeddingsClientTests` build their client on a stub handler, and the child process of `LocalServerProxyTests` (`tests/Mindweave.TestHost/Program.cs:156-190`) sends no embedding request.

**The change a later stage should make.**

1. `SdkMcpConnector.cs:159`: `UseProxy = true`. With a proxy variable set, the header's secret and every tool call's arguments and results for a server on this computer then go to the proxy in plain http. From reading, the suite stays green: no test process has a proxy variable, so the fake server is still reached directly.
2. `InfrastructureServices.cs:101`: give `EmbeddingsClient` a `new SocketsHttpHandler()`. The key of a local embedding server and the text of the user's conversations then go to the proxy. No test builds the real embedding client from the composition with a proxy set.

**How bad.** It is the P3-5 class, text and secrets going to a party the user did not choose, and the 0.7 fix closed it in the code for all three clients. The net closed it for one. A later change to the MCP handler (its settings are written out by hand, apart from the shared handler) can bring P3-5 back with CI green. The existing child-process test can carry both: one more command that connects the real MCP connector and one that embeds.

### P6-3: The `performance` workflow has no baseline for its runner, so green means only "under three times the class"

**What the user does.** The user opens a workspace with a thousand conversations, switches workspaces, or watches an answer stream.

**What goes wrong.** A slowdown of several times reaches `main` with the `performance` workflow green.

- D-051 and `performance.yml:3-6` say each case is compared with a baseline recorded on the runner's own hardware. `tests/perf-baselines/` holds one file, `darwin-arm64-apple-m5-10.json`. The baseline is keyed by system, architecture, processor name and count (`scripts/perf-baseline.py:43-49`), so no Linux runner ever matches, and hosted runners do not all have one processor.
- Without a baseline `compare` marks every case "new" and returns 0 (`perf-baseline.py:75-82`, `:107`). What is left is the class check inside each test, at three times its length on CI (`performance.yml:29`, `PerfBudget.cs`, `PerfCase.cs:32-37`): 300 ms for a direct reaction, 3 s for opening.
- On the development Mac the same cases sit far below that: a streamed chunk at 100k is 8.9 ms, a sidebar reload 1.2 ms, a switch to the large workspace 49 ms, start-up with 1,000 conversations 108 ms.
- Two smaller holes in the same script: a case the baseline has and the run did not measure is printed as "Not measured this run" and does not fail (`perf-baseline.py:88`, `:94-95`), so a case that stops running is not noticed; and a case the baseline lacks is "new" for ever. `answer: scroll step at 100k` (`AnswerRenderPerformanceTests.cs:102`) is measured and is not in the Mac baseline.

**The change a later stage should make.** Add a 60 ms wait to the UI-thread work of one streamed chunk (the "stream in the app: chunk" cases), or make the sidebar build every row again on a switch, sized to stay under 3 s on the runner. Run the `performance` workflow: from reading, it stays green, since each time is under three times its class and nothing is compared. `scripts/perf.sh` on the development Mac would flag it, but that script is not part of `scripts/test.sh full`, the merge gate.

**How bad.** The workflow never blocks a merge by design, so nothing new is let through that was held before. The harm is to "green and means it": the 0.8.16 gains (start-up from 5.2 s to 0.4 s) are guarded on CI only against a loss of about ten times, and the documents say otherwise. Either record a baseline for the runner under a fixed key (`MINDWEAVE_PERF_MACHINE` exists for this) or say in `performance.yml` and `testing.md` that CI checks the classes only and the baseline is the Mac's.

### P6-4: The licence notices that ship with the app are checked for seven names, not against what the build ships

**What the user does.** A person who gets 1.0.0 looks at `THIRD-PARTY-NOTICES.txt` next to the executable, or a licence holder does.

**What goes wrong.** The file is written by hand-run `scripts/third-party-notices.py` and committed. After a package is added or raised without running the script, the shipped file lacks a library or names an old version, and every test passes.

- `tests/Mindweave.Architecture.Tests/ThirdPartyNoticesTests.cs:11-20` (`Every_package_has_its_licence_text`) reads only the sections that are in the file: a package with no section cannot fail it. Its name and its summary ("the licence text of everything the app ships") claim more than it checks.
- `tests/Mindweave.Desktop.Tests/ThirdPartyNoticesTests.cs:7-16` checks that the file is in the output and that seven package names appear, without versions.
- Nothing compares the file with the packages the desktop project resolves (`Directory.Packages.props`, or `Mindweave.deps.json` in the test output, which lists them with versions).

Today the file is in step for every package pinned in `Directory.Packages.props` (compared by reading; transitive packages not compared).

**The change a later stage should make.** In `Directory.Packages.props` raise one shipped package that is not among the seven names (for example `CommunityToolkit.Mvvm`), or add a new package reference to `Mindweave.Desktop.csproj`, and do not run the script. From reading, the suite stays green and the published folder carries notices for a version it does not ship, or none for the new library.

**How bad.** MIT and Apache-2.0 ask that their text travels with the software; the project took care of this in November and wrote tests named for it. For a build given to other people the tests' claim should hold: one test that reads the resolved packages from `Mindweave.deps.json` and requires a section "name version" for each closes it.

### P6-5: The number of desktop shards is written twice in `ci.yml`, and raising only one of them silently leaves a shard's classes unrun

**What happens.** `ci.yml:32` lists the parts (`desktop-0`, `desktop-1`, `desktop-2`) and `ci.yml:41` sets `DESKTOP_SHARDS: 3`; the comment on line 31 says they must agree. STATUS.md "Next steps" says the Windows shards run 5 to 19 minutes and the job limit was raised to 30, so a fourth shard is a likely next change.

**What goes wrong.** Set `DESKTOP_SHARDS: 4` and leave the part list as it is: `test-shards.py` spreads the classes over four shards (`:59-68`), the three machines run shards 0 to 2 (`ci.yml:136-141`), and about a quarter of the desktop test classes run on no machine. Every job is green. The other mistake is safe: a part `desktop-3` with `DESKTOP_SHARDS: 3` ends with an error (`test-shards.py:82-83`).

**Why nothing sees it.** No step adds up the tests the shards ran or compares it with the assembly's count, and `script-checks.py` runs the shard script against a stand-in runner only.

**The change a later stage should make.** In a throw-away copy, run `scripts/test-shards.py run … --shards 4 --only 0`, `--only 1` and `--only 2` on the built desktop test assembly and add up the "Total:" lines; compare with a run of `--shards 3`. The difference is what CI would skip.

**How bad.** As the file stands today, nothing is skipped. It is written down because the fix for the slow Windows shards touches exactly these two lines, and the failure is silent. Deriving the part list and the count from one value, or one job that checks the parts against the count, removes it.
