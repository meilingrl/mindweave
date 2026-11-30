# The health check before 0.7.0: execution plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to carry out this plan task by task; the session that runs it dispatches the reviewers itself. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Carry out the review designed in [health-check-0.7.md](health-check-0.7.md) and bring the owner a short list of reliable findings, then see the chosen fixes through to a 0.7.0 candidate.

**How:** One session runs the check from a worktree at the audited commit. Scripts gather facts first; reviewers run in two waves; every finding gets a second agent; the session reads each surviving finding against the code and writes one report batch. Fixes are separate tasks under the rules of [AGENTS.md](../../AGENTS.md).

**Tools:** `git`, `python3`, `dotnet`, `gh`, `npx jscpd` for duplicated blocks, `scripts/test.sh`, `scripts/windows.sh`, `scripts/mailbox.sh`; the Agent and Workflow tools for reviewers.

**Spec:** [health-check-0.7.md](health-check-0.7.md). Section numbers below (§4, §5.3, …) refer to it. Executors read both.

## Global constraints

- The review changes no product code, test or document outside `docs/reviews/health-0.7/` (§2).
- Reviewers, reproducers and challengers run on the strongest model (§7).
- At most 6 findings per promise reviewer and 8 per code reviewer (§4, §5.3). No severity scale, no grades.
- A wave starts only after the owner has seen the estimate (wave 1) or the previous wave's report (wave 2) and said to go on (§8).
- Throwaway worktrees for reproductions go under `.claude/worktrees/` and are removed when their agent is done. A run from one sets `MINDWEAVE_DATA_DIR` to a folder inside it.
- The batch is written in English. Tags are created locally; pushing is on the owner's say.
- `STATUS.md`, `docs/changes.md` and the version change only in merges into `main`.

## Review focus

The ways this check itself is most likely to go wrong, and the step that guards each:

1. A reviewer drifts into local details and fills its limit with small things. Guard: the instructions of Task 4 Step 1, and the session's read in Task 4 Step 3 drops any finding without a concrete failure.
2. A reproduction test fails for a reason other than the finding. Guard: Task 4 Step 4 requires the failure message quoted and tied to the finding's path; the session checks it in Step 5.
3. A wave hits the usage limit part-way. Guard: every agent writes its file before it reports, and Task 4 Step 2 resumes by running only the agents whose files are missing.
4. `main` moves while the check runs, so a finding points at changed code. Guard: all reviewers read the tag `health-0.7-audited`; Task 7 Step 1 re-checks each finding at the tip of `main` before its fix starts.
5. The same defect arrives from two promises and is fixed twice, or its class is missed. Guard: Task 6 Step 1 merges duplicates and names the class; Task 7 Step 2 searches the class before fixing.

## Files

Everything the check writes is in `docs/reviews/health-0.7/`:

| File | Content |
| --- | --- |
| `README.md` | The one-page report (§9) |
| `scope.md` | The file list per reviewer, token counts, the estimate, actual use per wave |
| `mechanical.md` | Results of the mechanical checks (§6) |
| `facts/hotspots.py`, `facts/namespaces.py`, `facts/types.py`, `facts/clones.sh` | The fact scripts (§5.1) |
| `facts/hotspots.csv`, `facts/namespace-deps.csv`, `facts/cycles.txt`, `facts/fan-in.csv`, `facts/types.csv`, `facts/clones.md` | Their output |
| `p1-stored-data.md`, `p2-in-and-out.md`, `p3-keys.md`, `p4-runs.md`, `p5-model-input.md`, `p6-safety-net.md` | One per promise |
| `c1-structure.md`, `c2-hotspots-core.md`, `c3-hotspots-desktop.md`, `c4-redundancy.md` | One per code reviewer |
| `repro/<id>.md` | One per reproduced finding: the test source, the command, the quoted failure |

Finding IDs are the file's prefix and a number: `P1-1`, `C3-4`.

---

### Task 1: Freeze the target

- [ ] **Step 1: Check the start condition.** Run `git log --oneline main -30` and `git worktree list`. The Responses adapter and 清除全部数据 are merged, and no task worktree holds unmerged product code. If one does, stop and tell the owner.
- [ ] **Step 2: Tag and branch.** `git tag health-0.7-audited main`, then `git worktree add .claude/worktrees/health-0.7 -b task/health-0.7 health-0.7-audited`. Work from there.
- [ ] **Step 3: Create the batch.** `mkdir -p docs/reviews/health-0.7/facts docs/reviews/health-0.7/repro`, and a `README.md` holding only the title and the audited commit's hash.
- [ ] **Step 4: Commit.** `git commit -m "Health check 0.7: the batch and the audited commit"`.

### Task 2: Facts

All scripts take the repository root as their only argument, read `src/` only, skip `bin/` and `obj/`, and write into `facts/`.

- [ ] **Step 1: `facts/hotspots.py` → `hotspots.csv`.** Columns: `path,lines,commits,fix_commits,tasks`. `commits` counts non-merge commits since 2026-11-01 that touch the file; `fix_commits` those whose subject matches `fix` without regard to case; `tasks` the distinct merge commits into `main` whose range contains them. Sorted by `commits * lines`, descending.
- [ ] **Step 2: Check it.** `ConversationService.cs` and `SummaryNetworkHomeViewModel.cs` are in the first ten rows, each with `lines` over 1,000.
- [ ] **Step 3: `facts/namespaces.py` → `namespace-deps.csv`, `cycles.txt`, `fan-in.csv`.** A namespace depends on another when one of its files has a `using` for it or names it in full. `namespace-deps.csv`: `from,to,files`. `cycles.txt`: every cycle among `Mindweave.*` namespaces, one per line. `fan-in.csv`: `type,referencing_files`, the 50 types named in the most other files.
- [ ] **Step 4: Check it.** No edge runs from `Mindweave.Core` to another project (the architecture tests already hold this; a hit means the script is wrong).
- [ ] **Step 5: `facts/types.py` → `types.csv`.** Columns: `type,path,lines,public_members,constructor_parameters`, for types with more than 300 lines or more than 8 constructor parameters.
- [ ] **Step 6: `facts/clones.sh` → `clones.md`.** `npx jscpd src --format csharp --min-lines 12 --min-tokens 100 --reporters markdown --output docs/reviews/health-0.7/facts`. Generated files and migrations are excluded with `--ignore`.
- [ ] **Step 7: Commit** the scripts and their output: `git commit -m "Health check 0.7: facts"`.

### Task 3: Mechanical checks, scope and estimate

- [ ] **Step 1: Run the checks of §6** and write each command, its result and its duration into `mechanical.md`: `dotnet build Mindweave.slnx -warnaserror`; `scripts/test.sh full`; `dotnet format --verify-no-changes`; `dotnet list package --vulnerable --include-transitive`; `dotnet list package --outdated`; `gh run list --branch main --limit 5`; a Release publish that is started once and shows its window. A failure is recorded as a finding `M-<n>`.
- [ ] **Step 2: Draw the file lists.** For each of the ten reviewers, list in `scope.md` the files it starts from: for P1 to P6 from the table in §4, for C1 to C4 from §5.2 and the facts (C2 and C3: the first 12 rows of `hotspots.csv` in their projects). Include the tests of those files for P1 to P5.
- [ ] **Step 3: Estimate.** For each list, tokens = characters / 3.5. Estimate per reviewer = list tokens × 3. Estimate per second agent = 150,000. Write per wave: the expected total (2 findings per reviewer) and the ceiling (every limit filled). These factors are starting figures; Task 4 Step 6 corrects them.
- [ ] **Step 4: Commit**, then show the owner `mechanical.md` and the estimate for wave 1. **Stop until the owner says to go on.**

### Task 4: Wave 1 (P1 to P4)

- [ ] **Step 1: Dispatch the four reviewers at once**, each with these instructions, with its promise, its file list and its output file filled in:

```
You review one promise of Mindweave at the commit tagged health-0.7-audited.
Change nothing except your output file.

The promise: <text from §4>.
Your question: where can this promise break?
Start from these files, and read them whole: <list>. Leave the list when a
trail leads out, and say that you did.

First read STATUS.md ("Not verified yet") and
docs/reviews/claude-auto-health-20261112/README.md. Do not report what
STATUS.md already tracks or what that batch verified. A row of that batch
that was never verified and threatens the promise may be reported; cite it.

A finding states: what the user does; what goes wrong; the path through the
code with file and line; how bad it is for the promise. Write nothing that
has no concrete failure. No style remarks, no severity labels.

At most 6 findings, ordered by harm. Fewer is normal. If nothing serious
turns up, say so and list what you tried.

Write <output file> with: the findings (IDs <prefix>-1 …), then "Found
sound" (what you examined and trust, in a few lines), then "Not looked at".
Report back only the IDs and one line each.
```

- [ ] **Step 2: Wait for all four.** If the usage limit stops the wave, resume later by dispatching only the reviewers whose output file is missing.
- [ ] **Step 3: Read every finding against the code yourself.** Drop a finding that has no concrete failure or whose path does not exist as described; note each drop and its reason at the end of the reviewer's file.
- [ ] **Step 4: Dispatch one reproducer per surviving finding**, each in its own throwaway worktree at the tag:

```
A reviewer claims this defect in Mindweave: <the finding, in full>.
Try to reproduce it with a test in this worktree. Follow the patterns of
the neighbouring tests. Do not fix anything.

Write docs/reviews/health-0.7/repro/<id>.md in the main batch at <path>
with: the verdict (reproduced / not reproduced), the full test source and
its file path, the command you ran, and the failure output quoted. Say in
one sentence why that failure is this defect and not something else. If you
could not reproduce it, say what you tried and whether you think the claim
is wrong or only hard to reach.
```

For a P6 finding (wave 2) the second paragraph instead reads: "Show it by breaking the product code the test or CI step should guard, and running that test or step: quote that it stays green. Give the exact change you made."

- [ ] **Step 5: Check each reproduction.** The quoted failure follows from the finding's path. Mark each finding in its file as reproduced, not reproduced (moved to a short list at the end), or dropped. Remove the throwaway worktrees.
- [ ] **Step 6: Record the cost** in `scope.md`: tokens per agent and the wave's total, and the corrected factors for wave 2 (actual ÷ estimated).
- [ ] **Step 7: Commit**, then show the owner the reproduced findings of wave 1 in a few lines each, the cost, and the corrected estimate for wave 2. **Stop until the owner says to go on.**

### Task 5: Wave 2 (P5, P6, C1 to C4)

- [ ] **Step 1: Dispatch P5 and P6** with the instructions of Task 4 Step 1, **and C1 to C4** with these:

```
You review the code of Mindweave from above the level of features, at the
commit tagged health-0.7-audited. Change nothing except your output file.

Your lens: <row from §5.2>.
Start from the facts in docs/reviews/health-0.7/facts/ and from these
files, read whole, with their history (git log -p where it helps): <list>.

Also read the maintainability items in STATUS.md and
docs/reviews/claude-auto-structure-20261106/. For each that falls under
your lens, say whether it still holds and whether it is the right cut.

A finding has five parts:
1. The problem, named at the level of design, not of one line.
2. The evidence, checkable by anyone: rows of the facts, fix commits by
   hash, the places a pattern repeats.
3. What it costs: a recent change that was harder or broke because of it,
   or a roadmap item of 0.7.x to 0.9.0 (STATUS.md) that will run into it.
4. The better shape, in a few lines: the types after the change and what
   moves where. No better shape, no finding.
5. The size (S, M, L) and what protects behaviour while it is made.
If the finding breaks a rule written in docs/architecture.md, name the
section.

No naming or formatting remarks, and no taste without cost. At most 8
findings, ordered by cost to the project. Fewer is normal.

Write <output file> with the findings (IDs <prefix>-1 …), then "Well
built" (what you would not change, in a few lines), then "Not looked at".
Report back only the IDs and one line each.
```

- [ ] **Step 2: Wait, resume if needed, and read every finding against the code**, as in Task 4 Steps 2 and 3. A code finding is dropped when its evidence cannot be checked or it offers no better shape.
- [ ] **Step 3: Reproduce the P5 and P6 findings** as in Task 4 Steps 4 and 5.
- [ ] **Step 4: Dispatch one challenger per surviving code finding.** It receives parts 1, 2 and 4 of the finding, not the reviewer's reasoning:

```
Someone proposes this change to Mindweave's code: <problem, evidence,
better shape>. Argue the opposite as well as it can be argued: that the
current shape is right, that the evidence does not show what it claims, or
that the proposed shape is worse (what it breaks, what it costs, what it
makes harder). Read the code and its history first. Then give your honest
verdict: stands / stands with a different shape / does not stand, and your
strongest objection in three sentences.
```

- [ ] **Step 5: Settle each code finding.** It stays when its evidence stands and a better shape survives; the challenger's strongest objection is appended to it. A finding the challenger defeats is moved to a short "did not stand" list with the reason.
- [ ] **Step 6: Record the cost** in `scope.md` and **commit**.

### Task 6: The report

- [ ] **Step 1: Merge duplicates and name classes.** Where two findings are one defect, keep one and cite the other. For each finding, name the class it belongs to (for example "a write that is not checked after a refusal").
- [ ] **Step 2: Classify the code findings.** Architectural (names a section of `architecture.md`; fixed before 0.7.0 by D-042) or ranked (the owner picks).
- [ ] **Step 3: Write `README.md`**, one page: the findings that stand, three or four lines each with a link, promise findings first, then architectural code findings, then the ranked ones; what was reviewed and found sound; what was not looked at, with the Windows claims read from code marked; the cost against the estimate.
- [ ] **Step 4: Add the batch's row** to `docs/reviews/README.md` and commit.
- [ ] **Step 5: Give the owner the report.** The owner decides which promise findings are put off, changes any classification, and picks the ranked code findings to fix before 0.7.0. **Stop until the owner has decided.**
- [ ] **Step 6: Merge the batch into `main`** under AGENTS.md "Parallel agents": the version's third number, a `docs/changes.md` section, STATUS.md (the fixes chosen under "In progress"; what is put off, with its roadmap stage), the tag `v<version>`.

### Task 7: Fixes

One task per class of defect or per refactoring, each in its own worktree from `main`, each merged under AGENTS.md. Independent ones run in parallel; refactorings that touch the same files run one after another.

- [ ] **Step 1: Re-check at the tip.** Confirm the finding still holds on `main`.
- [ ] **Step 2: Search the class.** Look for every other place with the same defect, and list them in the task's first commit message.
- [ ] **Step 3 (a defect): add the kept test** from `repro/<id>.md`, see it fail, fix the class, see it pass, run `scripts/test.sh full`.
- [ ] **Step 3 (a refactoring): pin the behaviour first.** Add the tests the finding's part 5 names where they are missing and commit them green; then change the shape with no change to behaviour; `scripts/test.sh full` stays green. Look and feel touched by it is shown to the owner on screenshots.
- [ ] **Step 4: Merge**, and mark the finding in the batch's `README.md` with the version that fixed it (the one edit the batch receives after its merge).

### Task 8: The candidate

- [ ] **Step 1: macOS.** `scripts/test.sh full` at the candidate commit.
- [ ] **Step 2: CI** green on `main` for that commit (`gh run list --branch main --limit 1`).
- [ ] **Step 3: Windows.** A full run on the Windows hardware at the candidate commit, ordered through `scripts/mailbox.sh` by SHA; the Windows-specific claims of the report are checked in the same run.
- [ ] **Step 4: Wrap up.** Move the design and this plan to `docs/history/design/` in the same merge; update "Last verified" in STATUS.md; remove the worktree and branch; delete the tag `health-0.7-audited` if the owner has no use for it.
- [ ] **Step 5: Tell the owner** how to try the candidate, what was run, and what was not verified. The owner calls 0.7.0.
