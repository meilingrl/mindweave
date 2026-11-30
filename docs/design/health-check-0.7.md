# The health check before 0.7.0

Shaped with the owner on 2026-11-30. It is the "full health check" of roadmap stage 1 in [STATUS.md](../../STATUS.md). The earlier check is [the 2026-11-12 batch](../reviews/claude-auto-health-20261112/README.md).

## 1. Why

- 0.7.0 is the first version whose files leave the machine (shares, backups, diagnostic packages). Three lines of work start from it in parallel in 0.7.x. Both need a foundation that holds.
- The 2026-11-12 check covered 18 areas evenly with 181 agents and about 20 million tokens. It produced 225 findings; 171 were low or info, 101 of those were never verified, and they needed a triage of their own.
- Since then `src` and `tests` gained about 110,000 lines, and the suite grew from 892 tests to about 3,500. The same plan would cost far more and bury the important findings deeper.

## 2. Goals and limits

Goals:

- Review in depth the few things the product stands on, each traced through every layer.
- Judge the code itself from above the level of features: structure, hotspots, redundancy, and code that keeps breaking.
- Every finding the owner sees is reliable: reproduced, or backed by evidence anyone can check.
- The spend is known before each wave and can be stopped between waves.

Not goals:

- Even coverage of the repository.
- Grades, scorecards, a gap round, lists of low or info findings.
- A deep review of look and feel, accessibility, documents, repository hygiene or performance. These get the mechanical checks of §6 only.
- Following a fixed process. A reviewer may leave its file list when a trail leads out, and says so.

Must not happen:

- A finding reaches the owner that nobody tried to reproduce or to refute.
- A reviewer pads its report to look thorough.
- A refactoring changes behaviour without a test that pins the behaviour first.
- The review changes product code. Fixes are separate tasks (§8).

## 3. Approaches considered

| | Shape | Trade-off |
| --- | --- | --- |
| A | By subsystem, ranked by risk: one deep reviewer per heavy folder | Easy to bound. Misses defects that cross layers, and a reviewer of one folder drifts into local details |
| B | By promise: the few things the product must never get wrong, each traced through all layers | Finds cross-layer defects and stays on what matters. Needs a file list per promise to stay bounded |
| C | Only what is new since 2026-11-12, plus a re-check of the old high findings | Cheapest. Skips the old foundations exactly where new code leans on them |

The owner chose B (2026-11-30), and added the code area of §5 as an area of its own.

## 4. The promises

Each review takes one promise and answers one question: where can this promise break? The file list is where the reviewer starts, not a fence.

| # | Promise | Starts from |
| --- | --- | --- |
| P1 | Stored data survives every upgrade, backup, restore and erase | `Infrastructure/Sqlite/` with the migrations, `Application/Storage/`, `Application/Startup/`, the erase code |
| P2 | What leaves or enters the app is safe and correct: share, import, manual backup, diagnostic package | `Infrastructure/Share/`, `Import/`, `ManualBackup/`, `Diagnostics/` and their Application counterparts |
| P3 | Keys stay safe and go only where the user chose | `Infrastructure/Credentials/`, the connections code in `Application/Models/`, the key sweep, the `Ai/` clients' request building |
| P4 | A run always ends in a state the user can read and continue | `Application/Conversations/`, `Application/Tools/`, `Infrastructure/Ai/`, `Infrastructure/Tools/`, MCP |
| P5 | The model receives what the user thinks it receives: branching, context, summaries, caching | `Core/Context/`, `Core/Branches/`, `Core/Summaries/`, `Application/Summaries/`, the request assembly |
| P6 | The safety net works: the tests test what they claim, CI is green and means it, a Release build starts | `tests/`, `.github/workflows/`, `scripts/` |

Rules for a promise review:

1. One reviewer per promise, on the strongest model, reading whole files rather than excerpts.
2. The reviewer reads the open rows of [STATUS.md](../../STATUS.md) "Not verified yet" and the earlier batch first. It does not report what STATUS.md already tracks or what the earlier batch verified. A row of the earlier batch that was never verified and threatens the promise is reported, with the old row cited.
3. A finding states: what the user does, what goes wrong, the path through the code, and how bad it is for the promise. A finding without a concrete failure is not written down.
4. At most 6 findings per promise, ordered by harm. Fewer is normal. "Nothing serious found", with the list of what was tried, is a valid report.
5. No severity scale. A finding either threatens the promise (it is reported) or does not (it is dropped).

## 5. The code area

This area asks a different question: seen from above the features, is the code well built? It covers:

- **Conformance to the architecture.** MVVM kept in fact, not only in the tests: logic in code-behind, view models that reach into views or storage, services that know about the UI. One-way dependencies between projects are enforced by the architecture tests; the review looks for what the tests cannot see: dependency webs inside a project, cycles between namespaces, types everything depends on.
- **Hotspots.** Files that are large, change often, and attract fixes.
- **Missing abstractions.** The same shape written three or more times; parallel hierarchies; switches that grow with every feature.
- **Redundancy.** Duplicated logic, dead code, two mechanisms for one job.
- **Code that resists change.** Hard to read, hard to extend, or patched again and again in the same place.

### 5.1 Evidence first

A script gathers the facts before any reviewer reads code. Reviewers start from the facts, so they do not spend their effort discovering them. The facts are:

- per file: lines, commits since 2026-11-01, commits whose message says fix, the number of distinct tasks that touched it;
- the dependency graph between namespaces inside each project, with cycles and the most depended-on types;
- duplicated blocks found by a clone detector;
- per type: public members and constructor parameters, as a rough sign of too many responsibilities.

A first look on 2026-11-30 (`7e7fb85`) gives the starting list. Commits are since 2026-11-01:

| File | Lines | Commits | Of which fixes |
| --- | --- | --- | --- |
| `ViewModels/Pages/SummaryNetworkHomeViewModel.cs` | 1,272 | 36 | 4 |
| `Views/Pages/SummaryNetworkCanvas.cs` | 1,260 | 30 | 4 |
| `Application/Conversations/ConversationService.cs` | 1,119 | 37 | 4 |
| `Application/Conversations/AnswerRunner.Run.cs` | 990 | 29 | |
| `Infrastructure/Ai/ChatCompletionsClient.cs` | 953 | 22 | 6 |
| `ViewModels/Conversations/ConversationViewModel.cs` | 759 | 34 | 4 |
| `Infrastructure/ApplicationServices.cs`, `Desktop/CompositionRoot.cs` | | 34, 33 | |
| `Views/Pages/SettingsHomeView.axaml`, `Desktop/App.axaml`, `Desktop/UiText.cs` | | 38, 31, 23 | 3, 7, 7 |

The list is refreshed at the audited commit.

### 5.2 Four reviewers

| # | Lens | Reads |
| --- | --- | --- |
| C1 | Structure: layers, MVVM in fact, dependency webs, composition (`CompositionRoot`, `ApplicationServices`, `PageFactory`) | the dependency facts, the composition code, a sample of views and view models chosen from the facts |
| C2 | Hotspots in Application and Infrastructure | the top hotspot files of those projects, whole, with their history |
| C3 | Hotspots in Desktop | the top hotspot view models and views, whole, with their history |
| C4 | Redundancy and missing abstractions across the solution | the clone report, then the families of similar types: stores, runners, clients, panels, settings pages |

The maintainability items already in STATUS.md (EXC-3, EXC-4, the ConversationService extraction, splitting `AnswerRunner.RunAsync`) and the [2026-11-06 structure review](../reviews/claude-auto-structure-20261106/README.md) are inputs. A reviewer says whether each still holds and whether it is now the right cut.

### 5.3 What a code finding is

A code finding cannot be reproduced with a failing test, so its bar is different:

1. **The problem**, named at the level of design, not of one line.
2. **The evidence**, checkable by anyone: the facts of §5.1, the list of fix commits, the places a pattern repeats.
3. **What it costs**: which recent change was harder or broke because of it, or which roadmap item of 0.7.x to 0.9.0 will run into it.
4. **The better shape**, sketched in a few lines: the types after the change and what moves where. A finding with no better shape to offer is not a finding.
5. **The size** of the change (S, M, L) and what protects behaviour while it is made.

At most 8 findings per reviewer, ordered by cost to the project. Naming and formatting remarks are out, and so is taste without cost.

## 6. Mechanical checks

Run once at the audited commit, by script, with no reviewer: the build with warnings as errors; `scripts/test.sh full`; `dotnet format --verify-no-changes`; vulnerable and outdated packages; the latest CI run on `main`; a Release build that starts. A failure here is a finding as it stands.

## 7. Reliability

- **Promise findings: reproduce.** One second agent per finding, in a throwaway worktree, writes a test that fails because of the finding. If it cannot, it says why, and the finding is dropped or reported as "not reproduced" in a separate short list. The test's source is kept in the report batch, and the fix task starts by adding it: it is the test that authorizes the fix ([AGENTS.md](../../AGENTS.md), "Human in the loop").
- **P6 findings: mutate.** A claim that a test or a CI step does not catch what it should is reproduced by breaking the product code in the throwaway worktree and showing that the suite or the step stays green.
- **Code findings: challenge.** One second agent per finding gets the finding and the code, not the reviewer's reasoning, and argues the opposite: the current shape is right, or the proposed shape is worse. A finding stays when its evidence stands and the better shape survives. The challenger's strongest objection is printed with the finding.
- **The session running the check reads every surviving finding against the code itself** before it goes into the report.
- Reviewers, reproducers and challengers all run on the strongest model.
- Windows-specific claims are marked as read from code until the Windows run of §8.

## 8. Order and control

The check starts when the code changes of roadmap stage 1 are merged: the Responses adapter and 清除全部数据. The tidy-up items that wait on the owner do not hold it back. The audited commit gets the tag `health-0.7-audited`. Step 0 is read-only and may be prepared and tried earlier; its scripts live in the report batch, not in `scripts/`.

| Step | What runs | Agents, about | The owner decides after it |
| --- | --- | --- | --- |
| 0 | Mechanical checks and the facts of §5.1 | scripts only | nothing |
| 1 | P1 to P4, then their reproductions | 4 + up to 24 | whether wave 2 runs as planned |
| 2 | P5, P6, C1 to C4, then reproductions and challenges | 6 + up to 44 | which findings are fixed before 0.7.0 |
| 3 | Fixes | by task | accepts refactorings; calls 0.7.0 |
| 4 | Full macOS run, CI, and a full Windows run at the candidate commit | none | |

The second number is the ceiling, reached only if every reviewer fills its limit; about 40 agents in all is the expectation, against 181. Before wave 1, step 0 counts the tokens of each file list, and the owner sees an estimate for the wave and gives the go-ahead. The estimate for wave 2 is corrected by what wave 1 actually used. Each wave reports its token use, and the next wave does not start before the owner has seen the report of the one before. A wave that reaches the usage limit resumes; it is not restarted.

Fixes:

- Fixes go by class of defect: before fixing a finding, the whole class is searched for, and one fix covers it.
- A promise finding is fixed before 0.7.0 unless the owner puts it off.
- A code finding about architecture is fixed before 0.7.0 (D-042: an architectural problem is never left). A finding is about architecture when it breaks a rule written in [architecture.md](../architecture.md), whichever reviewer found it; the finding names the rule. A large or tangled file that breaks no such rule is not. The report shows the classification, and the owner can change it. The other code findings are ranked, and the owner picks which are done before 0.7.0; the rest go to STATUS.md with the roadmap stage they belong to.
- A refactoring is a task of its own, in its own worktree. It starts by pinning the behaviour with tests where they are missing, and changes no behaviour. Refactorings that touch the same files run one after another.
- What does not block 0.7.0 is listed in STATUS.md.

## 9. The report

One batch in `docs/reviews/`, in English:

- `README.md`: one page. The findings that stand, each in three or four lines with a link; what was reviewed and found sound; what was not looked at; the cost.
- one file per promise and per code reviewer, with the full findings, the reproduction tests or the challenger's objections;
- the facts of §5.1 as tables, with the scripts that made them;
- the results of the mechanical checks, and the file lists with the estimated and actual cost per wave.

Nothing else is written. This design moves to `docs/history/design/` in the merge that finishes the check.

## 10. Left to the session that runs it

- The exact file lists, drawn at the audited commit.
- The tools for the facts of §5.1 (a clone detector, the dependency graph), as long as they run locally and add no package to the product.
- The wording of the reviewers' instructions, within §4, §5 and §7.
- Whether a wave runs as one workflow or as separate agents.
