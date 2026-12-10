# The compute day: run sheet

Drafted 2026-12-08 on `task/compute-day-plan`; the owner chose the seven lines the same day. The date of the day is the owner's to set.

**Goal.** Spend one day's large quota on work that makes 1.0.0 safer and leaves things the owner can use afterwards: reliable findings, failing tests, a leaner test suite, prototypes to look at, and material for other people.

**Shape.** Seven lines, each a session of its own in its own worktree, each fanning out to agents. The day reads, checks, drafts and prepares. Merging happens on the days after, one branch at a time through the dispatcher.

## 1. Rules for the day

1. **The Mac runs one full suite at a time.** Agents use `scripts/test.sh quick NAME`. Two full runs are planned: `scripts/test.sh timings` in the morning (line E needs it, and every line reads its result), and `scripts/test.sh full` at night on whatever is ready to merge first. Builds use `MSBUILDDISABLENODEREUSE=1` and `-m:4`.
2. **Every line saves as it goes.** Each agent writes its result to a file in the line's output folder and commits before it reports. A line that stops halfway leaves usable files.
3. **Each line has its own worktree** from the frozen commit (rule 4): `git worktree add ../mindweave.worktrees/<line> -b task/<line> <commit>`. A run of the app sets `MINDWEAVE_DATA_DIR` inside the worktree.
4. **One frozen commit.** The dispatcher names the commit of `main` the day starts from. Lines A, D and E read the code at that commit, so their results agree with each other.
5. **Models.** Fable 5.2 reads, decides, schedules and takes the work that resolves a risk. Opus 5.5 writes, fixes and tests concrete code, and takes marginal tasks with next to no risk. Each line below names both.
6. **No line changes requirements or architecture.** A gap found there comes back as a proposal for the owner ([AGENTS.md](../../AGENTS.md), "Changing requirements or architecture").
7. **Nothing counts as done on a reviewer's word.** A finding needs a second agent that tried to refute it; a fix needs a failing test first; a removed test needs the name of the test that still catches the same break.
8. **Look and feel is the owner's.** Prototypes and real-window screenshots are shown, not accepted, on the day.
9. **Real services** are called only inside the budget the owner approved on 2026-12-06.

## 2. The lines

### A. The health check before 1.0.0

- **What.** The check of [health-check-0.7.md](../history/design/health-check-0.7.md), run again at the frozen commit: facts by script first, then reviewers per promise and per code area, a challenger for every finding, a reproduction for every survivor. Its caps per reviewer stay; the day widens the check with more promises, not more findings each.
- **Promises to add** to P1–P6 of 0.7: what was built since (quoting from outside, several connections, search by meaning, recaps and Extend, charts, import and the manual backup, zoom), and one promise for a first-time user: install, first key, first answer, with nothing of the owner's setup.
- **Models.** Reviewers and challengers: Fable. Reproductions as failing tests: Opus, read by the line's session before they count.
- **Output.** `docs/reviews/health-1.0/`, in the layout of `docs/reviews/health-0.7/`; failing tests on `task/health-1.0-repro`.
- **Done when** every finding in the report has a challenger's verdict and a reproduction or a stated reason there is none, and the session has read each one against the code.

### B. The open timing puzzles

- **What.** The Windows CI run-path timeouts (WebRunFlowTests, RunEndingTests, "Answer … is Streaming", VeryLongConversationTests) and the one-time 300 s hang of `WorkspacePerformanceTests.Smoke` on macOS ([STATUS.md](../../STATUS.md), "Next steps"). One agent per hypothesis reads every wait on the path: storage pauses, waits without a time limit in `ExitForRestartAsync` and `StartAsync`, the one UI thread under load, real-clock deadlines.
- **Models.** Fable throughout; Opus runs `scripts/test.sh repeat N … --load` for a hypothesis that names a test.
- **Output.** `docs/reviews/timing-20261208/`: per puzzle, the hypotheses tried, what refuted each, and either a cause with a failing or repeat-failing test, or the diagnostic to add so the next failure names its cause.
- **Done when** each puzzle ends in one of those two.

### C. The "Not verified yet" sweep

- **What.** Every item of that section in `STATUS.md` goes into one of four groups: an automated test can cover it; a real macOS window can show it; a real service can show it within the budget; only the owner or Windows hardware can. The first three groups are done on the day. The fourth becomes one hand-test list for the owner and one mailbox task for the Windows tester.
- **Models.** Sorting: Fable. Tests and real-window runs: Opus. Real-window runs go one after another, since there is one screen.
- **Output.** `docs/reviews/unverified-20261208/` with a table of every item, its group and its result; new tests on `task/unverified-sweep`. The items that leave `STATUS.md` are listed for the merge.
- **Done when** every item has a group and, for the first three groups, a result.

### D. Requirements against code against tests

- **What.** One agent per chapter of [requirements.md](../requirements.md) answers three questions for each numbered section: is it built, which test would fail if it broke, and does [architecture.md](../architecture.md) and the section's design say the same thing.
- **Models.** Fable.
- **Output.** `docs/reviews/requirements-trace-20261208/`: one table per chapter, and a short list of gaps, each as a proposal: fix the code, add a test, or reword the document.
- **Done when** every numbered section has a row, and a second agent has checked each claimed gap.

### E. The test suite: leaner, faster, clearer

- **Principle** (owner, 2026-12-08). Tests must be valuable. Restrained, targeted tests are a strength of this project; the day does not add tests for count or coverage. It removes the redundant and the stale, fills in the necessary, and speeds up the complex and slow. [testing.md](testing.md) stays the rule book.
- **What.**
  1. Inventory from the morning's `timings` run: per class, what it guards, its time, the version it came in with, and the tests that overlap it.
  2. A prune list: tests that guard removed behaviour, that repeat a storage rule in the desktop suite (testing.md, "Time budget"), or that another test fully covers. Each entry names the test that still fails when the guarded code is broken, and an agent breaks the code to show it.
  3. A slow list: the classes that set the floor of a shard, real waits that `ManualTime` can replace, repeated setup that a shared fixture can carry.
  4. A structure list: helpers written twice, folders that no longer match their namespaces, names that no longer say what is tested.
  5. A fill list, taken only from lines A and D: a promise or a requirement with no test that would fail.
- **Models.** Lists 1 to 5 and every decision to remove: Fable. The changes and the break-the-code checks: Opus.
- **Output.** `docs/reviews/tests-20261208/` with the five lists and the numbers before and after (tests, seconds per project, slowest shard); changes on `task/test-tuning`, in commits small enough to merge apart.
- **The course** names unit, functional and performance tests. The existing suite has all three; a short table in the report says which projects and categories are which. No test is written for it.
- **Done when** each list entry is applied, dropped with a reason, or left for the owner, and the numbers are measured on a quiet machine.

### F. Prototypes for later directions

- **What.** Standalone prototypes under `prototypes/`, two or three variants each, for: two-pane side-by-side reading (evolution D1); map-based exploration (D6); and the three open directions of [more-directions.md](../ideas/more-directions.md). Each uses the approved prototypes as its visual baseline and draws its own screenshots.
- **Models.** The shape of each variant: Fable. Building: Opus.
- **Output.** One folder per direction with a README: what each variant tries, how to run it with one command, what it leaves out.
- **Done when** each variant runs and its README is true. Choosing among them is the owner's, later.

### G. Material for 1.0.0

- **What.** A user guide for someone who has never seen the app; the install path through GitHub for macOS without notarization (D-066) and for Windows; `README.zh-CN.md`; the text of the 1.0.0 release notes drawn from [changes.md](../changes.md). Terms come from the glossary in architecture §2.3.
- **Models.** Drafts: Opus. An independent read against the app and the glossary, and of the Chinese against the English: Fable.
- **Output.** Drafts on `task/release-material`; every claim about the app checked against a run of it.
- **Done when** the reviewer's list is empty or handed to the owner.

## 3. Order

| When | What |
| --- | --- |
| The day before | The owner raises "Dynamic workflow size" in the Code settings. The dispatcher names the frozen commit and creates the seven worktrees. Line A's scope lists are drawn by script. |
| Morning | `scripts/test.sh timings` runs once, alone. Meanwhile A, B and D read; F and G draft. |
| Midday | E starts from the timings. C starts its tests; its real-window runs take the screen. A's challengers and reproductions run. |
| Evening | Each line writes its report. B and E run `repeat` checks one after another. |
| Night | One `scripts/test.sh full`, on the branch the dispatcher puts first. |
| The days after | The owner reads the reports and picks. Branches merge one at a time; E's fill list waits for A and D. |

Lines that depend on each other: E's fill list on A and D; C's `STATUS.md` changes and every merge on the dispatcher. The rest are independent.

## 4. If quota is left over

In this order: a second challenger round for line A on another model; more promises for A; more variants for F. Not: more findings per reviewer, or tests beyond E's fill list.

## 5. Needs the owner

- The date, and the word to start.
- "Dynamic workflow size", which only the owner can raise.
- After the day: which findings to fix, which prototypes to keep, the hand-test list of line C, and any proposal that touches requirements or architecture.
