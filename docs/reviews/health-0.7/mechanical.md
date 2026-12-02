# Mechanical checks

Run on macOS at the audited commit `f8b0463` (0.6.53), 2026-12-01, with no reviewer (design §6).

| Check | Command | Result |
| --- | --- | --- |
| Build, warnings as errors | `dotnet build Mindweave.slnx -warnaserror` | passed: 0 warnings, 0 errors |
| Full suite | `scripts/test.sh full` | passed: Core 946; Infrastructure 1,622 with 30 skipped; Desktop 4 shards, 1,227 tests, 0 failed, 152 skipped. Architecture 40 of 41: the one failure was this batch's own missing row in `docs/reviews/README.md`, added since |
| Format | `dotnet format Mindweave.slnx --verify-no-changes` | **fails: 146 errors** in 10 files, 131 of them in `tests/Mindweave.TestHost/Program.cs`. See M-2 |
| Vulnerable packages | `dotnet list Mindweave.slnx package --vulnerable --include-transitive` | none, in any project |
| Outdated packages | `dotnet list Mindweave.slnx package --outdated` | Avalonia 12.1.4 → 12.2.0; LiveMarkdown 2.5.1 → 2.8.0; ModelContextProtocol.Core 2.3.1 → 2.4.0; SkiaSharp 3.119.4 → 4.158.0; Microsoft.Data.Sqlite and Microsoft.Extensions 10.0.13 → 11.0.0; Microsoft.CodeAnalysis.CSharp 4.14.0 → 5.12.0; xunit.v3 3.2.2 → 4.0.3; Microsoft.NET.Test.Sdk 18.11.0 → 18.12.0 |
| CI on `main` | `gh run list --branch main` | `ci`: green on 0.6.51 and 0.6.52; the run for 0.6.53 was still going when this was written, and finished green (checked 2026-12-02). `performance`: **red**. See M-1 |
| Performance budgets | `scripts/perf.sh` | **3 budgets missed**, locally as on CI. See M-1 |
| Release build starts | `dotnet publish src/Mindweave.Desktop -c Release`, then the program started with a data folder of its own | passed: still running after 12 s, and it created its database, log folder and instance lock |

## Findings

### M-1: The `performance` workflow is red on `main`, and merges land on it

The workflow failed on 5 of the last 8 pushes to `main`, among them the last two merges (0.6.52 and 0.6.53). The same three tests fail each time:

- `SummaryNetworkSpatialTests.Thousand_conversations_load_within_300_ms_in_release`
- `SpatialLayoutTests.Thousand_dots_within_300_ms`
- `AnswerRenderPerformanceTests.Opening_a_conversation_with_many_turns_stays_within_budget`

CI runs them with `MINDWEAVE_PERF_BUDGET_SCALE: 3` and they still fail. A local run of `scripts/perf.sh` missed the same three: 380.5 ms against 300 ms, 615.5 ms against 300 ms, and 562.0 ms against 500 ms. The local run shared the machine with the reviewers, so its numbers are too high; the CI failures do not have that excuse.

Either the budgets are real and three of them are broken, or the workflow is too noisy to mean anything. In both cases a red run no longer stops a merge. This is the pattern of item 7 of the 2026-11-12 check (CI red for 12 runs), on the second workflow.

Not settled here: which of the two it is. It needs the three tests run alone on a quiet machine.

### M-2: `dotnet format` fails, and nothing checks it

146 formatting errors in 10 files. 131 are in `tests/Mindweave.TestHost/Program.cs` and 4 in `src/Mindweave.Application/Models/ModelSettingsService.cs`; both were already reported on 2026-11-12 (127 and 4). The other 11 are new since then, in 8 files. An `.editorconfig` exists now, but no CI step runs the check, so the count only grows. Small, and one command fixes it; the gap is the missing CI step.

**M-1 settled (2026-12-02, by the P6 review, see [p6-safety-net.md](p6-safety-net.md)).** Run alone, three times each, in Release on an idle machine: the layout of 1,000 dots takes about 480 ms (budget 300) and opening 60 turns about 745 ms (budget 500), both steady real misses; loading the network of 1,000 conversations passes at 92–95% of its budget, which is why the workflow flips. The layout code has not changed since 2026-11-24.
