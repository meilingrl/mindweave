# Real-service checks: the review, 2026-12-09

This is an independent challenge of the round's [plan](real-plan.md), [results](real-results.md),
[ledger](real-ledger.md) and every file in `real-output/`. Each claim was checked against the output, and where needed
against the probe's code and the app's code. The verdict per item is below. It replaces the "Result" column of
real-results.md where the two differ.

## What was run

- 11 steps on 2026-12-09, 11:44 to 13:36 UTC, on branch `task/real-checks` (from `main` at `0bb7a90`, version 0.9.0).
- Services that answered: deepseek-flash (steps 1 to 4, 6 and 7), embedding-3 on GLM and text-embedding-v4 on Model
  Studio (step 5), qwen4-max (step 11).
- Services that only refused: claude-opus-5-5 on Anthropic's own service (HTTP 401, the key is invalid), claude-sonnet-5-5
  on the relay (HTTP 403 `GROUP_DELETED` over Chat Completions, HTTP 404 over Messages), and Kimi and GLM chat (a wrong
  key and an unknown model, on purpose).
- 138 requests: 109 billed, 29 refused.
- New probes, all `[Trait("Category", "RealApi")]`, kept on the branch: `RealStageTraceProbe`, `RealConversationProbe`,
  `RealFailuresProbe`, `RealNodeTierProbe`, `RealEmbeddingProbe`, `RealAnswerCaptureProbe`, `RealReadFurtherProbe`,
  `RealCacheRunProbe`, `RealStableStartProbe`, the shared `RealProbe`, and the headless Desktop probe
  `RealAnswersDrawnProbe`. `ChatHarness` can take a real embedding client (test code only).

## Cost: 0.13 USD of the 2 USD approved

| Service | Requests billed | Input tokens | Output tokens | Price used (USD per million) | Cost USD |
| --- | --- | --- | --- | --- | --- |
| deepseek-flash | 58 | 69,962 | 29,180 | 0.30 / 1.20 | 0.0560 |
| embedding-3 (GLM) | 24 | 3,110 | — | 1.00 | 0.0031 |
| text-embedding-v4 (Model Studio) | 23 | 2,249 | — | 1.00 | 0.0022 |
| qwen4-max | 4 | 1,216 | 639 | 15.00 / 75.00 | 0.0662 |
| Refused requests, all services | 0 (29 refused) | 0 | 0 | — | 0.0000 |
| **Total** | **109** | | | | **0.1275** |

The ledger's 0.1274 is the sum of its rounded rows; unrounded, the total is 0.1275. The running total never passed 0.13,
far below the 1.80 stop line. 1.87 USD of the approval is left.

The ledger holds up:

- Every row matches the `USAGE` lines of its output file, and every product and sum is right.
- Two parts are estimates, both set high: about 3 requests of a first personal-note run whose test stopped before it read
  its counts (step 2, 0.0024 USD), and the two existing `RealApiTests` cases, which print no tokens (step 4, 0.0108 USD).
- The prices are upper bounds. deepseek-flash is at its peak list price, with cached input at the full price; the runs
  fell in DeepSeek's peak hours. qwen4-max is at the rate for unknown models, far above the list prices of earlier Qwen
  Max models. The embedding rate of 1.00 is about 14 times their list price of 0.5 CNY. The Claude prices in the plan
  match Anthropic's list (Opus 5.5: 4 / 20, cache reads 0.20; Sonnet 5.5: 2 / 10), but no Claude token was billed.
- The input counts include cached input: the app stores `prompt_tokens`, which contains it on every Chat Completions
  service (`ChatCompletionsClient.UsageOf`).
- The ledger counts what the app recorded in `ai_request`. A request the app does not record, or a run not kept in
  `real-output/`, would be missing. The margin to 2 USD is about 15 times the total, so this cannot change the outcome.

## Keys, secrets and the rules of the round

- **No key or secret** is in any output file or probe. A scan for key shapes found only the xUnit run id. The wrong-key
  case sends a made-up key (`wrong-mindweave-probe-key-0000…`); DeepSeek's "****0000" is the end of that made-up key.
  Error details pass through the app's scrubber (`AiHttp.ScrubbedAndShort`). The harness keeps keys in a
  `MemoryCredentialStore` and works in temporary folders. The profile files hold only address, model and protocol.
- **Nothing on the not-allowed list happened.** The branch changes only test `.cs` files and documents: no project or
  package file. The `openai` profile was not used; there is no OpenRouter run. The evaluation in step 8 used the current
  prompt edition (本版), not the English prompts of D-031. Every probe runs on a temporary data folder; `daily.sh` was not
  used. The outputs show only filtered test runs.
- The output files carry the local home path in stack traces and the relay's host name. This batch is not
  export-ignored, so they would go into the source package, as other recent batches do (`reply-quality-20261127`,
  `agent-tuning-20261207`). `scripts/package-source.sh` checks only development-line names, which these files do not
  contain.

## Every item, after the challenge

| Id | Outcome | What the output shows |
| --- | --- | --- |
| model-1 | covered | A real stream's stages and times: waiting 2.3 s, thinking 7.0 s, writing 5.2 s; longest pause 0.36 s; no stage under 0.3 s. The indicator's look is left to daily use. |
| model-2 | covered | A tool run's stages: waiting 12.1 s, thinking 0.28 s, tool 1.0 s, waiting 0.59 s, writing 0.17 s. Two stages were shorter than the 0.3-second transition (F9). |
| model-3 | covered on DeepSeek; not covered over Messages | Limit 256: the reasoning used all 256 tokens and the answer failed with `OutputLimit` and no text (F5). Limit 1,000,000: the answer completed, but the output cannot show whether DeepSeek took that limit (C1). Messages: the key was refused. |
| model-4 | not run | Not allowed: D-031, the English-prompt run. |
| import-0.6.18-4 | covered | Asked in the imported branch, the answer "琥珀，三岁。" uses the age, which only the received root turns hold; the question went into the user's own continuation. |
| 0.6.10-1 | covered | In 2 runs of 2, the model was sent the first 2,000 tokens of a 120-entry result, called `search_attachments` three times, and answered the planted 4.73 兆欧 of entry 87. |
| uipoints-0.5.11-2 | not run | What is left is the page staying put in a real window: daily use. |
| network-0.6.0-3 | failed: F1 | Five valid pairs with short notes. One reason shows the prompt's internal labels to the user: "S3把无砟轨道列为高铁快的原因，S2说明其稳定、少维护的优势。" |
| network-0.6.0-4 | covered | 11 conversations: one request for 2 nodes, 2 came. 31 conversations: the extra request asked for 1 and carried the shown questions; 3 nodes, all with valid bases. The `Recommended_nodes` reason also shows a label ("延伸S2未展开的锅炉机制", F1). |
| responses-0.6.52-1 | not run | No service with a key takes images over Responses. |
| responses-0.6.52-2 | not run | Not allowed: installing Ollama. |
| responses-0.6.52-3 | not run | Not allowed: no OpenAI key. |
| cache-0.6.47-1 | not covered | The official key is refused (HTTP 401) and the relay's too (HTTP 403). No cache count was read. |
| cache-0.6.47-2 | not covered | Not reached, for the same reason. |
| connections-0.6.42-2 | not run | Not allowed: installing a local server. |
| connections-0.6.42-4 | not covered | No Messages service accepted a request (F10). |
| passages-0.6.39-4 | not covered | `long-page` failed at its first request: the relay refuses the key. |
| note-0.6.38-2 | failed: F2 (the note); not covered this round (the titles) | The note was followed: traditional characters in the answer (49 to 0) and the summary (98 to 0). The summary's title was stored as "標題：蒸汽機車鍋爐動力原理". The titles half failed with the relay; deepseek-flash used an existing summary in `summary-topic` on 2026-12-06, with the previous answer prompt ([deepseek-flash-final.md](../agent-tuning-20261207/deepseek-flash-final.md)). |
| reasoning-0.8.21-1 | not run | Not allowed: installing Ollama. |
| reasoning-0.8.21-2 | not run | Not allowed: installing Ollama. |
| reasoning-0.8.21-3 | not run | Not allowed: no OpenRouter key. |
| agent-0.8.18-1 | not run | Not allowed: installing llama.cpp. |
| agent-0.8.18-2 | not run | Not allowed: installing LM Studio. |
| extend-0.8.14-2 | covered | Three nodes for the dot with a summary and three for the dot with only a recap, each extending that dot (C2). |
| charts-0.8.12-3 | covered | Five answers of six carried Mermaid: flowchart twice, timeline twice, sequenceDiagram. All five were read and laid out headless; none fell back to text. For the schedule the model chose a timeline, so a real Gantt block was not seen. |
| meaning2-0.8.6-1 | failed: F7 | Passages used meaning on both services. For one question of three, two keyword-only matches came above the part that meaning ranked first, on both services. |
| meaning1-0.8.3-1 | covered | 40 summaries indexed in 4 requests of 10 on both services; every search answered. |
| meaning1-0.8.3-2 | covered | First place 12 of 12 on both. Relevant parts: mean 0.593 (min 0.528) on embedding-3, 0.663 (min 0.579) on text-embedding-v4. |
| meaning1-0.8.3-3 | covered | A batch of 10 with one part of the app's largest size: both took it. 25 texts: embedding-3 took them; text-embedding-v4 refused anything over 10 (F8). |
| meaning1-0.8.3-4 | covered (confirmed) | All 15 searches returned 8 hits, the 3 about nothing in the set included (F6). |
| recaps-0.7.13-2 | covered | The key points went with the question and the answer gave the planted 237 mm (F11). |
| replyq-0.6.37-1 | not covered (reply quality); covered in part (stable start) | Reply quality: the relay refused every request. Stable start on qwen4-max: 0, 0 and 256 tokens read from the cache on prompts of 223, 350 and 461 tokens. This shows the cache is read and reported, not what a realistic start saves. |
| failures-0.6.36-3 | failed: F3, F4 | Wrong key: HTTP 401, shown as `Unauthorized` with the provider's text, on DeepSeek, Kimi, GLM, Model Studio and Anthropic. Unknown model: `ModelNotFound` on Kimi and Model Studio (404), but `InvalidResponse` on DeepSeek and GLM (400). |
| keys-0.6.35-4 | covered | 85 formulas of a real model (65 in a derivation, 20 in table cells with `\dfrac`, `\dbinom` and `\sqrt`) laid out; none refused, no plain-text fallback, nothing escaped. None was malformed, so the guard itself was not tested by real output. |
| newbranch-0.6.32-3 | covered | In a 新建分支 branch the answer was "QX-2209", planted only in the parent's turn. |

14 covered, 4 failed with a finding, 2 partly covered, 4 not covered, 11 not run: 35 items.

## What leaves "Not verified yet" at merge

These fragments of `STATUS.md` can go:

- "With a real model": "the generating indicator"; "reasoning and run status (with a reasoning model)". "The answer output
  limit" becomes "the answer output limit over Messages".
- Import (0.6.18, 0.6.19): "with a real model".
- 0.6.10: "a real model reading the rest of a long result".
- The network's quiet links: "the suggestions with a real model (the prompts changed)"; "Recommended nodes counted by
  conversations (0.6.0): with a real model". F1 becomes a fix.
- The personal note and summary titles (0.6.38): "a real model", once you agree that the 2026-12-06 run covers the
  titles. F2 becomes a fix.
- Extend (0.8.14): "延伸 with a real model".
- Charts (0.8.12): "a real model writing Mermaid".
- Search by meaning step 2 (0.8.6): "a real embedding service". F7 becomes a fix or a decision.
- Search by meaning step 1 (0.8.3): "a real embedding service and the quality of its matches; providers' batch limits;
  there is no similarity threshold, so the results nearly always fill 8 hits". The threshold becomes an open decision
  (F6).
- Answers that build on recaps (0.7.13): "a real model using the key points".
- Failures you can read (0.6.36): "a real service's error responses". F3 becomes a fix.
- Removing keys and the drawing guard (0.6.35): "a real model's malformed output".
- New branch (0.6.32): "a real model answering in a branch made with 新建分支".

These stay: the English prompts; a real model's tool steps while the page stays; Responses (0.6.52); cache points
(0.6.47); a real local server and Messages beyond three real checks (0.6.42); long-page passages on models other than
deepseek-flash (0.6.39); the reasoning field (0.8.21); a strict local server (0.8.18); reply quality and the stable start
on providers other than DeepSeek (0.6.37).

## Findings for you

**Defects to fix** (each can be reproduced by a test first):

- **F1. Reasons show internal labels.** The prompts name each summary "S1", "S2" and so on. 2 of the 15 reasons the model
  wrote this round use those labels. The reasons are shown to you, under the link suggestion and under 推荐理由
  (`LinkSuggestionsPanel`, `SummaryNetworkHomeView`). The parsers already map labels to summaries, so a label in a
  reason can be replaced by the summary's name; the prompts can also ask the model not to name labels.
- **F2. Traditional title labels are kept.** The title rules strip only "标题：", "标题:", "Title:" and "Title："
  (`SummaryRules`, `ConversationRules.TitlePrefixes`). With a personal note asking for traditional characters, the model
  wrote "標題：", and it stayed in the summary's title. The same can happen to a conversation's title. Adding "標題："
  and "標題:" to both lists fixes the class.
- **F3. An unknown model reads as an invalid response on DeepSeek and GLM.** Both answer HTTP 400 without the
  `model_not_found` code the app looks for: "The supported API model names are …" and "模型不存在，请检查模型代码。".
  The provider's text is still shown. Kimi and Model Studio answer 404 and are shown right.
- **F7. Weak keyword matches outrank a strong meaning match in passages.** For "手机用了两年为什么充一次电用不了多久？",
  番茄工作法 (sharing "一次") and 标准轨距 (sharing "用了") came above 锂电池老化, which meaning ranked first with a
  clear lead. The right part still came third of 8. A merge that lets a strong meaning hit lead, or that weighs very
  common character pairs low, would fix it.

**Decisions for you:**

- **F4. DeepSeek echoes the last four characters of a refused key.** "Your api key: ****0000 is invalid" stays in the
  error detail. The full key is always scrubbed; four characters reveal little. Masking such tails is possible but not
  needed.
- **F5. The output limit's floor and a reasoning model.** At the lowest allowed limit, 256, deepseek-flash spent the
  whole limit on reasoning and the answer failed with nothing. The setting's note suggests lowering the limit for shorter
  answers. The note could mention reasoning models, or the floor could be higher for them.
- **F6. A similarity threshold.** Every search returned 8 hits. Questions about nothing in the set topped out at 0.31 to
  0.38 on both services; every relevant part scored 0.528 or more. On this set a threshold between about 0.40 and 0.52
  would drop the weak-only results and keep every relevant hit on both services. Scores differ by model, so a threshold
  would be set per model or relative to the top hit.
- **F8. Batches stay at 10.** text-embedding-v4 refuses more than 10 texts a request; the app's 10 fits exactly.
  embedding-3 took 25. A larger batch would break Model Studio.

**Observations:**

- **F9. Very short stages.** In the tool run, thinking lasted 0.28 s and writing 0.17 s, both under the indicator's
  0.3-second transition; the first request showed only "waiting" for 12 s. A headless test can replay this sequence to
  check how the indicator treats stages shorter than its transition.
- **F11. Key points made the model search first.** It called the key points an automatically generated summary,
  searched twice for the original discussion, found none, and then answered from the key points. That cost two extra
  requests.

**Needs you:**

- **F10. Two keys no longer work.** The relay's key belongs to a deleted group (HTTP 403 `GROUP_DELETED`), and Anthropic
  refuses the `claude-official` key (HTTP 401 `invalid x-api-key`). Re-enter them with
  `scripts/real-api.sh configure anthropic` and `scripts/real-api.sh configure claude-official`. The relay profile's
  address is `https://api.pinaic.com`, with no `/v1`. Over Chat Completions the relay answers there, but the app posts
  Messages requests to `{address}/messages`, which got nginx's 404. For Messages the address likely needs `/v1`; this is
  unproven while the key is refused. With working keys, steps 8 to 10 are estimated at 0.60 USD, within what is left.

## Corrections to real-results.md

- **C1. model-3.** "DeepSeek accepted max_tokens 1,000,000 without refusing … the refuse-then-resend path was not
  exercised" is not shown. `ChatCompletionsClient.SendAsync` resends within the stated limit inside one recorded
  request, so a refusal and its resend leave the same single completed row. Whether DeepSeek took 1,000,000 is unknown.
- **C2. extend-0.8.14-2.** "The last restates a key point rather than extending it" is not shown. The key points are
  about fire tubes and heating area; pistons are not among them.
- **C3. network-0.6.0-3.** One reason, not two, names labels (it names S3 and S2); the second case is the recommended
  node's reason. And you do see the reasons: the labels are internal, the reasons are not.
- **C4. meaning1-0.8.3-4.** The questions about nothing scored 0.311 to 0.384 at the top; 0.251 was an 8th hit.
- **C5. model-2.** The 1,408 cached tokens are for the run's two requests together; the output does not split them.
- **C6. recaps-0.7.13-2.** "Called the search tools twice" is read from the 4 requests and from the answer's own words;
  the calls are not printed.

## Before merging this branch

- This branch adds the folder `docs/reviews/unverified-20261208/` but not its row in `docs/reviews/README.md`. The row
  is on `task/unverified-sweep` (`f5edd40`), with `items.md`, which real-plan.md links. Alone, this branch fails
  `DocsRulesTests.Every_review_batch_is_in_the_reviews_index`. Merge the sweep branch first, or with this one.

## Round 2 (2026-12-12)

The owner re-entered both keys and said yes to steps 8, 9 and 10 on 2026-12-12, with a cap of 0.80 USD for the round.
Branch `task/real-checks-2`, from `main` at `787bcbb` (0.9.14). Runs from 18:17 to 18:31 UTC on 2026-12-11 (02:17 to
02:31 on 2026-12-12, local time). Outputs: `real-output/round2-*`. Spent 0.64 USD; 0.78 of the 2 USD in all
([real-ledger.md](real-ledger.md)).

### What was run

- **The relay's key works now.** `Workspace_names` on the relay was refused at once: "ModelNotFound HTTP 404: <html> …
  nginx/1.28.3 (Ubuntu)". This is F10's address problem, not the key: `The_service_lists_models` passed (it costs
  nothing). The 403 `GROUP_DELETED` of round 1 is gone.
- **The relay profile was changed** (F10, F12). It is now `https://api.pinaic.com/v1`; it was `https://api.pinaic.com`.
  The old file is kept beside it as `anthropic.env.20261212-before-v1.bak` in `~/.config/mindweave-dev/claude-auto/`.
  The model and the protocol were not changed. With `/v1`, `RealMessagesTests.An_answer_streams…` passed through the
  relay over Messages, and the evaluation reached the relay's Chat Completions at `/v1/chat/completions`.
- **The relay profile now names claude-opus-5-5 over Messages.** The plan assumed claude-sonnet-5-5 over Chat
  Completions. The evaluation always uses Chat Completions (`RunEvalRealTests.StartReal`), so step 8 ran on Opus 5.5
  over Chat Completions, priced at 6.00 / 30.00 (1.5 times Opus's list price) with a cap of 0.40.
- **Step 8** ran 5 of the 8 scenarios and stopped at the cap: "场景：5 个（5 个运行完成）", "费用（全部） | 0.3748". Not
  reached: follow-up-on, long-page, summary-jumps.
- **Step 9** failed at the run's second request, twice, with the same error (F13). The 6-minute wait was never reached.
- **Step 10** passed on claude-official: the run at its request limit, a run with a tool, stopping mid-stream, follow-up
  questions, a branch question and a summary, all over Messages. On the relay only the first request ran (it passed);
  the relay's flows were left out to keep step 10 within the cap.

### Every item of steps 8 to 10, after round 2

| Id | Outcome | What the output shows |
| --- | --- | --- |
| replyq-0.6.37-1 (reply quality) | covered in part | Opus 5.5 through the relay: 5 scenarios ran, all completed, every check passed: "检查通过 \| 16 / 16", "全部检查通过的场景 \| 5 / 5". branch-term and branch-paragraph did not restate the parent ("与上一级回答重合 0%"); simpler used no tool; two-readings gave both 58.6 and 176 days. follow-up-on, long-page and summary-jumps did not run (the cap). |
| note-0.6.38-2 (summary titles) | covered | summary-topic: the model called `search_summaries` and `search_conversations`, not the web, and built on the existing summary: "✓ 用上已有的总结". It cited the summary once, and the citation was valid ("有效出处／写出的编号 \| 1 / 1"). |
| passages-0.6.39-4 | not covered | long-page was not reached: the evaluation stopped at its cap first. |
| cache-0.6.47-1 | failed: F13 | The first request wrote the start to the cache: "#1 Completed prompt 1295, read 0, written 1291, output 75". The second request, after the first tool call, was refused (HTTP 400). |
| cache-0.6.47-2 | not covered | Not reached: the run failed before the 6-minute wait. |
| connections-0.6.42-4 | covered on claude-official; on the relay in part | claude-official: `A_run_calls_a_tool…`, `A_run_at_its_request_limit…`, `Stopping_mid_stream…`, `Follow_up_questions…`, `A_branch_question…` and `A_summary_from_a_real_service…` all passed over Messages. The relay: one streamed answer passed over Messages at `/v1`; its flows were not run. |

### Findings

**A defect to fix:**

- **F13. A tool run over Messages fails at its second request when the model declares prompt caching.** The probe's
  run asked claude-opus-5-5 to read three ledgers with a tool, with reasoning and prompt caching declared and a 5-minute
  lifetime. The first request completed with a tool call. The second, carrying the call's thinking block back, was
  refused in both runs: "HTTP 400: messages.1.content.0: Invalid `signature` in `thinking` block. The block is bound to
  a different conversation." On the same service and model, tool runs without caching declared passed in this round:
  `A_run_calls_a_tool…` (3 requests) and `A_run_at_its_request_limit…` (2 requests). The cause is not established.
  The cache marks are the clearest difference; the probe also differs in its Chinese question, its long tool results
  and its output limit of 1,024. If the cause is the cache marks, every tool run fails on a Claude connection that
  declares reasoning and prompt caching. A fix should start by recording the two request bodies; a failing try costs
  about 0.008 USD.

**A decision for you:**

- **F12. A relay may serve Messages only under `/v1`.** On the relay, Chat Completions and the model list answer at the
  bare host and at `/v1`, but Messages only at `/v1/messages`; `/messages` gets nginx's 404. The app shows that 404 as
  "找不到模型或服务地址" ("model or address not found"), which points the right way. The connection check could say
  more when a Messages address without `/v1` gets a 404: suggest adding `/v1`.

**Observations:**

- **F14. The relay's price is not known.** At 6.00 / 30.00, Opus 5.5 cost about 0.07 USD a scenario. At Anthropic's list
  price (4.00 / 20.00) the same run would cost 0.25. The 0.40 cap therefore stopped step 8 after 5 scenarios.

### Still needs you

- **The profile change.** The relay profile now ends in `/v1` (F12). Keep it, or restore the backup.
- **What is left of steps 8 to 10.** About 0.25 USD at the relay rate for the three scenarios left of step 8 (long-page
  covers passages-0.6.39-4); about 0.20 for step 10's flows on the relay. Step 9 waits for F13's fix, then about 0.20.
  1.22 USD of the 2 USD approval is left.

### Step 9 after the F13 fix (2026-12-12)

`RealCacheRunProbe` ran twice at 6921c65, the commit merged as 0.9.18, and passed both times (6 min 39 s and 6 min 40 s).
Only the second run's report was saved: [round2-step09-final.txt](real-output/round2-step09-final.txt).

| Item | Result | Evidence |
| --- | --- | --- |
| cache-0.6.47-1 | covered | Each request of the run read what the one before wrote: "#1 … read 0, written 1291", "#2 … read 1291, written 2312", "#3 … read 3603, written 2287", "#4 … read 5890, written 2287". The run completed with 3 tool calls. |
| cache-0.6.47-2 | covered | After 6 minutes the next question read nothing from the cache and wrote the start again: "#1 Completed prompt 1889, read 0, written 1885"; its second request read that back ("read 1885"). |

Across the 7 requests, 12,669 tokens were read from the cache and 11,288 written. The closing answer used 4,002 of the
probe's 4,096 output tokens, most of them thinking. The app itself asks for 32,000 on Messages
(`MessagesClient.DefaultOutputTokens`), so this limit is the probe's alone.

Steps 9 and 10 on claude-official are now fully covered. What is left needs only the relay: the three step-8 scenarios
(long-page covers passages-0.6.39-4) and step 10's flows on the relay, about 0.45 USD together. 0.54 USD of the
approval is left.
