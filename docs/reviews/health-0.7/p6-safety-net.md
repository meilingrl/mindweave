# P6 The safety net works

Reviewed at `health-0.7-audited` (`f8b0463`, 0.6.53). No file under `src/`, `tests/`, `scripts/` or `.github/` differs between that tag and the review worktree. I read CI, the test scripts, the fakes in `tests/Mindweave.Testing`, the skipped tests and the architecture tests. I ran the three performance tests of M-1 on their own. Done with Opus 5.5 at medium effort after the model switch, so the depth is lower than the other P reviews.

**M-1's open question, settled: two of the three budgets are real misses, and the third is at the edge.** Release build, the three tests alone (`MINDWEAVE_PERF=1`, scale 1), three runs on the development Mac (Apple M5, 74% idle, no reviewers running):

| Test | Budget | Runs | Verdict |
| --- | --- | --- | --- |
| `SpatialLayoutTests.Thousand_dots_within_300_ms` (shape "220 roots") | 300 ms | 472.7, 481.3, 486.3 ms | real miss, about 1.6× the budget, steady |
| `AnswerRenderPerformanceTests.Opening_a_conversation_with_many_turns_stays_within_budget` | 500 ms | 749.5, 756.8, 732.1 ms | real miss, about 1.5× the budget, steady |
| `SummaryNetworkSpatialTests.Thousand_conversations_load_within_300_ms_in_release` | 300 ms | 275.3, 286.3, 285.9 ms | passes, at 92–95% of the budget |

The spread between runs is under 4%, so these numbers are not noise. The third test passes alone but fails when the machine is busy. On CI, at three times the budget, the workflow flips between green and red (`gh run list --workflow performance`: 14 of the last 24 pushes to `main` red), so the CI runner also sits near the limit. The spatial layout code (`src/Mindweave.Desktop/SummaryNetwork/SpatialLayout*.cs`) has not changed since 2026-11-24, before the workflow existed. So the layout miss does not come from a recent merge. Either the budget was never met for the "220 roots" shape, or it was set on other numbers. The test stops at the first shape that misses, so the other three shapes ("one binary tree", "1,000 sessions without branches", "one session with 1,000 branches") are never measured while the first one fails.

## P6-1: The layering rule searches for the text "Mindweave.Infrastructure", so a relative name passes, and one Desktop service already uses an Infrastructure type

**What can go wrong unseen.** `LayeringTests.Desktop_mentions_infrastructure_only_in_the_composition_files` is meant to keep Infrastructure types out of every Desktop file except `Program.cs`, `CompositionRoot.cs` and `AppHost.cs`. It checks this by searching each file's text for the string `Mindweave.Infrastructure` (`tests/Mindweave.Architecture.Tests/LayeringTests.cs:53`). Inside `namespace Mindweave.Desktop.*`, C# resolves `Infrastructure.X` to `Mindweave.Infrastructure.X`, so a file that writes the relative name passes the rule. So does a `global using` in an allowed file.

**Evidence.** `src/Mindweave.Desktop/Services/AppStartup.cs:29` and `:53` take and keep `Infrastructure.Hosting.AppPaths`, and line 207 reads its paths. The code has been there since `496bed1` (2026-11-13), and the rule has passed on it at every merge since. I matched every type name declared only in `src/Mindweave.Infrastructure` against Desktop sources outside the three allowed files. This is the only real use. The two other matches are in comments (`ISystemShell.cs:88`, `UiText.Share.cs:7`).

`ViewModelBoundaryTests` does not cover the gap either: it excludes `Mindweave.Desktop.Services` on purpose (`ViewModelBoundaryTests.cs:21-27`).

**How bad.** It does not reach the user: this is about structure. It matters for the promise because the rule is green while its claim is false. A rule that checks the compiled Desktop assembly, as `ViewModelBoundaryTests` does (fields and constructor parameters whose type comes from the Infrastructure assembly, outside the composition types), would catch every way of writing the name. It would fail on `AppStartup` today.

**Reproduced and read.** Reproduced by mutation: [repro/P6-1.md](repro/P6-1.md). The session read the path against the code at `health-0.7-audited` and it holds: `LayeringTests.cs:53` searches the text for `Mindweave.Infrastructure`; `AppStartup.cs:29` and `:53` write `Infrastructure.Hosting.AppPaths` relative.

## P6-2: `ManualTime` fires a one-shot timer again on every later advance, and fires a timer the code has turned off

**What can go wrong unseen.** A test that drives a one-shot timer through `ManualTime` sees it fire on every later `Advance`. A real `TimeProvider` fires it once. Code that forgets to re-arm a timer, or that expects a turned-off timer to stay quiet, then passes its test while the real app behaves differently.

**Evidence.** `tests/Mindweave.Testing/ManualTime.cs:96` re-arms a fired timer at `_now + timer.Period`. For a one-shot timer the period is `Timeout.InfiniteTimeSpan` (−1 ms), so its next due time is already in the past, and every later `Advance`, even `Advance(TimeSpan.Zero)`, fires it again. Lines 116 and 137 do the same with a due time of `InfiniteTimeSpan`. So `CreateTimer(..., Timeout.InfiniteTimeSpan, ...)` and `Change(Timeout.InfiniteTimeSpan, ...)`, which mean "never" to a real timer, mean "at the next advance" here.

Today all three one-shot timers in `src` dispose themselves when they fire and check that they are still current: `WorkspaceNamePreparation.cs:393-409`, `RecommendationService.cs:437-452`, `WorkspaceNewsViewModel.cs:470-480` with `Dismiss` at 171-176. So no test passes falsely on this now.

**How bad.** Nothing wrong reaches the user today. This is the P4-4 class in a fake every waiting test uses: the next one-shot timer written without that guard would be green on behaviour the real timer never has. The fix is two lines: treat a negative period or due time as "never".

**Reproduced and read.** Reproduced by mutation: [repro/P6-2.md](repro/P6-2.md). The session read the path against the code at `health-0.7-audited` and it holds: `ManualTime.cs:96` re-arms a fired timer at `_now + Period`, and `:116`, `:137` set `Due = _now + dueTime`, with no case for `Timeout.InfiniteTimeSpan`.

## Found sound

- **CI runs what `scripts/test.sh suite` runs**, in Release with warnings as errors (`TreatWarningsAsErrors` in `Directory.Build.props:7`), on Linux and Windows. It runs every project, the script checks, a known-vulnerable package check, and Windows' real Credential Manager. The quarantined tests run separately and never block; none is quarantined now.
- **The desktop shards cannot leave a class out.** `scripts/test-shards.py` lists the classes from the built assembly at run time, so the timings file only balances the shards. An empty shard is never started (with no `-class`, an empty shard would run everything). Every machine of one system computes the same assignment. Any shard that fails, or that is ended by the hang watch, fails the job.
- **The skipped tests.** About 30 Infrastructure skips and about 150 Desktop skips were checked. All are one of these:
  - the screenshot galleries (their assertions only set up the scenes);
  - real-service and eval tests run by `scripts/real-api.sh`;
  - performance tests run by `scripts/perf.sh` and the `performance` workflow;
  - the real-data upgrade trial;
  - platform tests that run where their platform is. The Windows-only file-locking, sharing and rename tests run on `windows-latest`. The Linux-skipped label-measuring test runs on Windows. The real key-store tests run on Windows CI and in `full` on macOS.

  None guards something that no CI job or merge gate runs.
- **The fakes, beyond P4-4.** I compared the event order of `FakeChatClient` with the three adapters:
  - Usage comes first in the fake but after `Completed` in Chat Completions and Responses. Every consumer reads the stream to its end, so the order does not matter. The only early `break`, in `ModelSettingsService.cs:567`, needs no usage.
  - The fake never sends `ResponseStarted`, which only the request record reads.
  - Calls followed by a clean `Completed`, text before a failure, a stream ending without a finish, and cut-off or filtered ends: each is a shape at least one adapter produces.

  `MemoryCredentialStore` is wrapped by the same `RecordKeys` decorator as the real store, so log scrubbing is exercised. Its listing of every item, whatever the data folder, is how P3-2 was reproduced.
- **The other architecture rules** work on compiled types or Roslyn syntax (`ViewModelBoundaryTests`, `InterfaceBoundaryTests`, `CatchPolicyTests`). `SeamTests.Only_the_request_paths_read_credentials` searches for the text `ICredentialStore`. Every holder of the store names that interface, so it has no relative-name hole like P6-1.
- **No test method lacks an assertion**, except a disposal, a smoke test, a "draws without an exception" test, and `CompositionTests.Every_registered_service_resolves`. The last one resolves every root and view registration of the real composition, which is the nearest CI comes to "the app starts".

## Not looked at

- **A Release build starting.** CI builds and tests in Release but never publishes or starts the program. The mechanical check started a published build once by hand. I did not repeat it.
- I ran no full suite and no CI run. I did not try to bisect when the two performance budgets were last met.
- I did not compare every test name with what its body checks. I looked for empty assertions and for fake shapes only.
- `scripts/script-checks.py`, `scripts/test-timings.py`, the `stress` workflow and `tests/Mindweave.TestHost`.
- Linux as a product platform. There, `CredentialStores.ForPlatform` returns a store that refuses every call. Tests always use `MemoryCredentialStore`, so the app's behaviour with no key store is never run on Linux.
