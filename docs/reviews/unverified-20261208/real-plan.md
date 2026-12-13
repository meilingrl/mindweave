# Real-service checks: the plan, within 2 USD, 2026-12-09

The group-3 items of [items.md](items.md) (branch `task/unverified-sweep`, `f5edd40`): 35 items that a real AI or
embedding service can show. You approved at most 2 USD for real calls in this round (2026-12-09). The plan below spends
an estimated **0.88 USD**. A retry of every step would still stay under 1.80.

## Rules of this round

- No step starts that could take the running total past **1.80 USD**. The total is kept in
  [real-ledger.md](real-ledger.md), from the tokens each service reports, after every step.
- Keys stay in the keychain. Every run goes through `scripts/real-api.sh test|eval <profile> [name]`, which passes the key
  only to the test process.
- Not allowed in this round: installing anything (Ollama, LM Studio, llama.cpp, packages), OpenAI's own service and
  OpenRouter (no keys), the English-prompt run of D-031, and your real data.
- Another line may run tests on this Mac. Only filtered runs: build once with
  `MSBUILDDISABLENODEREUSE=1 dotnet build tests/Mindweave.Infrastructure.Tests -m:4`, then call the script with
  `MSBUILDDISABLENODEREUSE=1` set, so its `dotnet test` only checks the build is current.
- New probes are small tests with `[Trait("Category", "RealApi")]`. They stay on this branch for you to judge later.
  Each writes the tokens of its requests to the file `MINDWEAVE_REAL_REPORT` names, for the ledger.

## Prices used (USD per million tokens)

| Profile | Model | In | Out | Where the price comes from |
| --- | --- | --- | --- | --- |
| default | deepseek-flash | 0.30 | 1.20 | Peak list price ([free-trial.md](../../design/free-trial.md), read 2026-11-22). Cached input counted at the full price, so an upper bound |
| claude-official | claude-opus-5-5 | 4.00 | 20.00 | Anthropic's list price. Cache writes 5.00 (5 minutes) or 8.00 (1 hour); cache reads 0.20, counted here at 4.00 |
| anthropic (relay) | claude-sonnet-5-5 | 3.00 | 15.00 | Anthropic's list is 2.00 / 10.00. The relay's own price is not known, so 1.5 times the list |
| dashscope | qwen4-max | 15.00 | 75.00 | Not known with confidence: the rate for unknown models |
| kimi, glm, openai (relay) | kimi-k3.1-pro, glm-5.3, gpt-6.1-sol | 15.00 | 75.00 | The same. In this plan they get only refused requests, which are not billed |
| glm, dashscope (embeddings) | embedding-3, text-embedding-v4 | 1.00 | — | Both list at about 0.5 CNY (0.07 USD); 1.00 leaves a wide margin |

## Steps, by value per cost

| Step | Items | Profile | Test or probe | Requests | Tokens in / out (est.) | Estimated USD | Running total |
| --- | --- | --- | --- | --- | --- | --- | --- |
| 1 | model-1, model-2 | default | Probe `RealStageTraceProbe` | 5 | 5k / 2k | 0.01 | 0.01 |
| 2 | import-0.6.18-4, newbranch-0.6.32-3, recaps-0.7.13-2, note-0.6.38-2, extend-0.8.14-2 | default | Probe `RealConversationProbe` (five cases) | 13 | 13k / 4k | 0.01 | 0.02 |
| 3 | failures-0.6.36-3, model-3 | default, claude-official (messages); kimi, glm, dashscope refusals only | Probe `RealFailuresProbe` | 4 billed + 2 titles; about 12 refused | 5k / 1.5k | 0.03 | 0.05 |
| 4 | network-0.6.0-3, network-0.6.0-4 | default | `RealApiTests` `Link_suggestions…` and `Recommended_nodes…`; probe `RealNodeTierProbe` | 10 | 16k / 5k | 0.02 | 0.07 |
| 5 | meaning1-0.8.3-1 to -4, meaning2-0.8.6-1 | glm (embedding-3), dashscope (text-embedding-v4) | Probe `RealEmbeddingProbe` | about 18 per provider | 12k per provider / — | 0.03 | 0.10 |
| 6 | charts-0.8.12-3, keys-0.6.35-4 | default, then no service | Probe `RealAnswerCaptureProbe`, then the headless Desktop probe `RealAnswersDrawnProbe` (free) | 12 | 9k / 10k | 0.02 | 0.12 |
| 7 | 0.6.10-1 | default | Probe `RealReadFurtherProbe`, two runs | 10 | 32k / 2k | 0.02 | 0.14 |
| 8 | replyq-0.6.37-1 (reply quality), passages-0.6.39-4, note-0.6.38-2 (titles) | anthropic (relay, chat_completions) | `RunEvalRealTests`: the eight explanation scenarios, with a cap of 0.30 | about 25 | 32k / 10k | 0.25 | 0.39 |
| 9 | cache-0.6.47-1, cache-0.6.47-2 | claude-official (messages) | Probe `RealCacheRunProbe` | 6 | 33k / 1.5k | 0.20 | 0.59 |
| 10 | connections-0.6.42-4 | anthropic (messages), then claude-official (messages) | `RealMessagesTests` and `RealApiTests` over Messages | 1 + 13 | 16k / 4k | 0.15 | 0.74 |
| 11 | replyq-0.6.37-1 (stable start) | dashscope | Probe `RealStableStartProbe` | 4 | 5k / 0.8k | 0.14 | 0.88 |

Dropped first if the ledger runs ahead of the estimates: step 11, then step 10, then step 9.

## What each step checks, and how it runs

Commands run from the worktree root, after the build above.

1. **Stages of a real answer.** A reasoning model's long answer, then a run with one tool call. The probe records every
   stage change of the live answer (`AnswerStage`: waiting, thinking, writing, tool, done) with its time: the wait for the
   first token, pauses, and stages shorter than the indicator's 0.3-second transition. The look of the indicator in a
   real window is left to daily use.
   `scripts/real-api.sh test default RealStageTraceProbe`
2. **Conversation features with a real model.** Each case plants a fact and checks the answer uses it:
   a question at the end of an imported shared file (the answer builds on the received turns);
   a question in a 新建分支 (New branch) branch (the parent's turns are its context);
   a question matching a recap's key points in another conversation;
   a personal note asking for traditional characters, on an answer and on a summary;
   延伸 (Extend) on a dot with a summary and on a dot with only a recap (three items, each extending that dot).
   `scripts/real-api.sh test default RealConversationProbe`
3. **Real error responses and the output limit.** Through the app: a wrong key, an unknown model, a limit of 256 tokens on a
   question that needs a long answer (does the answer stop with the output-limit mark, or fail when reasoning takes it
   all), and a limit of 1,000,000 (refused, then sent again within the stated limit). The billed cases run only with
   `MINDWEAVE_REAL_PROBE_BILLED=1`; on kimi, glm and dashscope only the refused requests run, which are not billed.
   `MINDWEAVE_REAL_PROBE_BILLED=1 scripts/real-api.sh test default RealFailuresProbe`;
   `MINDWEAVE_REAL_API_PROTOCOL=messages MINDWEAVE_REAL_PROBE_BILLED=1 scripts/real-api.sh test claude-official RealFailuresProbe`;
   `scripts/real-api.sh test kimi RealFailuresProbe` (and `glm`, `dashscope`).
4. **Links and recommended nodes.** The two existing cases (1 and about 7 requests). The probe seeds 11 conversations with
   summaries straight into the schema (tier 2: two nodes asked for), then 31 (the top tier), and checks the automatic
   extra request and the number and bases of the nodes the model gives.
   `scripts/real-api.sh test default Link_suggestions`; `… Recommended_nodes`; `… RealNodeTierProbe`
5. **Search by meaning with a real embedding service.** A fixed set of about 40 parts and 12 questions, each with one
   known relevant part, and 3 questions with none. Built through the app's index (10 texts a request). Reported as
   numbers: hit in first place, hit among the 8, the score of the relevant part against the 8th, and the top score of the
   questions with no relevant part (do weak hits fill the 8). Step 2's passages for three questions. Batch limits: one
   request of 10 texts with one at the app's largest part size, and one of 25 (a refused batch is not billed). The probe
   uses the profile's address and key with the model in `MINDWEAVE_REAL_EMBEDDING_MODEL`. It needs an optional real
   embedding client in `ChatHarness` (test code only). A 404 from dashscope's workspace address is a finding, not a retry.
   `MINDWEAVE_REAL_EMBEDDING_MODEL=embedding-3 scripts/real-api.sh test glm RealEmbeddingProbe`;
   `MINDWEAVE_REAL_EMBEDDING_MODEL=text-embedding-v4 scripts/real-api.sh test dashscope RealEmbeddingProbe`
6. **Real answers drawn by the app.** Six questions through the app's answer prompt: a process, a history in dates, a
   message exchange, a project schedule (a Gantt chart, which the app does not draw), and two rich in formulas and tables.
   The answers are saved to a file. A headless Desktop test reads that file (it skips without it) and draws each answer:
   charts drawn or shown as text with the reason, and any formula or block that trips the drawing guard.
   `MINDWEAVE_REAL_CAPTURE=<file> scripts/real-api.sh test default RealAnswerCaptureProbe`, then
   `MSBUILDDISABLENODEREUSE=1 MINDWEAVE_REAL_CAPTURE=<file> dotnet test tests/Mindweave.Desktop.Tests -m:4 --filter "FullyQualifiedName~RealAnswersDrawnProbe"`
7. **Reading the rest of a long result.** A tool returns a long text (not a page) whose answer lies past the part sent;
   does the model call 检索附件 (search attachments) to read on, and answer from it. Two runs, since the choice varies.
   `scripts/real-api.sh test default RealReadFurtherProbe`
8. **Reply quality on another model.** The eight explanation scenarios on Claude Sonnet 5.5 through the relay's Chat
   Completions: branch-term, branch-paragraph, simpler, two-readings, summary-topic (matching summary titles),
   follow-up-on, long-page (passages) and summary-jumps. The cap stops it before 0.30. If the relay refuses, the same on
   claude-official at about 0.33, only if the ledger allows.
   `MINDWEAVE_RUN_EVAL_PRICES=3,15 MINDWEAVE_RUN_EVAL_BUDGET=0.30 MINDWEAVE_RUN_EVAL_REPORT=<file> scripts/real-api.sh eval anthropic branch-term,branch-paragraph,simpler,two-readings,summary-topic,follow-up-on,long-page,summary-jumps`
9. **Cache points in a long run, and the 5-minute lifetime.** A Messages run with the lifetime at 5 minutes and three tool
   calls, each returning about 2,500 tokens, so the start passes the minimum a model caches. Each request's tokens read
   from and written to the cache show the points moving along the run. After 6 minutes, one more question: nothing of
   the run is read any more and the start is written again.
   `MINDWEAVE_REAL_API_PROTOCOL=messages scripts/real-api.sh test claude-official RealCacheRunProbe`
10. **Messages beyond three checks.** First one request through the relay over Messages (attempts through a relay failed
    before, [ask-anywhere.md](../../design/ask-anywhere.md)), and listing the relay's models (free). Then on whichever
    passes, the relay at 0.11 or claude-official at 0.15: the run at its request limit (2 requests), and the app's flows
    over Messages: stopping mid-stream, follow-up questions, a branch question, and a summary.
    `MINDWEAVE_REAL_API_PROTOCOL=messages scripts/real-api.sh test anthropic RealMessagesTests.An_answer_streams`;
    `scripts/real-api.sh test anthropic The_service_lists_models`; then with the profile that passed:
    `… A_run_at_its_request_limit`, `… Stopping_mid_stream`, `… Follow_up_questions`, `… A_branch_question`,
    `… A_summary_from_a_real_service`.
11. **The stable start on another provider.** Three questions in one conversation on qwen4-max; the input read from the
    cache on each request (qwen reported cached input on 2026-12-07).
    `scripts/real-api.sh test dashscope RealStableStartProbe`

## Every item

| Id | Item | Step | Profile | Test or probe | Requests | Estimated USD | Not run: why |
| --- | --- | --- | --- | --- | --- | --- | --- |
| model-1 | The generating indicator with a real model | 1 | default | `RealStageTraceProbe` | 5 | 0.01 | |
| model-2 | Reasoning and run status with a reasoning model | 1 | default | `RealStageTraceProbe` | in step 1 | in step 1 | |
| model-3 | The answer output limit with a real model | 3 | default, claude-official | `RealFailuresProbe` (limit cases) | in step 3 | in step 3 | |
| model-4 | The English prompts with a real model | — | — | — | 0 | 0 | Not allowed: D-031, you chose daily use over a paid run |
| import-0.6.18-4 | An imported conversation continued with a real model | 2 | default | `RealConversationProbe` (import) | 2 | in step 2 | |
| 0.6.10-1 | A real model reading the rest of a long result | 7 | default | `RealReadFurtherProbe` | 10 | 0.02 | |
| uipoints-0.5.11-2 | A real model's tool steps while the page stays | — | — | — | 0 | 0 | What is left is the page staying put in a real window, which daily use judges. Real models' tool steps were seen in the 2026-12-07 evaluation and run checks on four services, and step 1 records a real run's steps |
| network-0.6.0-3 | Link suggestions with a real model | 4 | default | `RealApiTests.Link_suggestions…` | 1 | in step 4 | |
| network-0.6.0-4 | Recommended nodes counted by conversations | 4 | default | `RealApiTests.Recommended_nodes…`, `RealNodeTierProbe` | 9 | 0.02 | |
| responses-0.6.52-1 | Images over Responses | — | — | — | 0 | 0 | The only Responses service with a key is your relay, which strips images; OpenAI's own service and OpenRouter have no key, Ollama needs an install, and a Responses profile for another service needs you to enter its key |
| responses-0.6.52-2 | Tool calls over Responses on a local Ollama | — | — | — | 0 | 0 | Not allowed: installing Ollama |
| responses-0.6.52-3 | OpenAI's own service | — | — | — | 0 | 0 | Not allowed: no OpenAI key |
| cache-0.6.47-1 | Cache points in a long run against the real service | 9 | claude-official | `RealCacheRunProbe` | 6 | 0.20 | |
| cache-0.6.47-2 | The 5-minute cache lifetime against the real service | 9 | claude-official | `RealCacheRunProbe` | in step 9 | in step 9 | |
| connections-0.6.42-2 | A real local server (Ollama or LM Studio) on this Mac | — | — | — | 0 | 0 | Not allowed: installing a local server |
| connections-0.6.42-4 | Messages beyond three real checks | 10 | anthropic, claude-official | `RealMessagesTests`, `RealApiTests` over Messages | 14 | 0.15 | |
| passages-0.6.39-4 | Long-page passages with models other than deepseek-flash | 8 | anthropic | `RunEvalRealTests`, long-page | in step 8 | in step 8 | |
| note-0.6.38-2 | A real model reading the personal note and the summary titles | 2, 8 | default; anthropic | `RealConversationProbe` (note); `RunEvalRealTests`, summary-topic | 3 | in steps 2 and 8 | |
| reasoning-0.8.21-1 | The thinking fold with a real Ollama model | — | — | — | 0 | 0 | Not allowed: installing Ollama |
| reasoning-0.8.21-2 | Whether Ollama accepts reasoning sent back with tool calls | — | — | — | 0 | 0 | Not allowed: installing Ollama |
| reasoning-0.8.21-3 | Whether OpenRouter accepts reasoning sent back with tool calls | — | — | — | 0 | 0 | Not allowed: no OpenRouter key |
| agent-0.8.18-1 | llama.cpp with `--jinja`, with a long branch | — | — | — | 0 | 0 | Not allowed: installing llama.cpp |
| agent-0.8.18-2 | LM Studio, with a long branch | — | — | — | 0 | 0 | Not allowed: installing LM Studio |
| extend-0.8.14-2 | 延伸 (Extend) with a real model | 2 | default | `RealConversationProbe` (extend) | 2 | in step 2 | |
| charts-0.8.12-3 | A real model writing Mermaid | 6 | default | `RealAnswerCaptureProbe`, `RealAnswersDrawnProbe` | 8 | 0.02 | |
| meaning2-0.8.6-1 | Search by meaning step 2 with a real embedding service | 5 | glm, dashscope | `RealEmbeddingProbe` (passages) | in step 5 | in step 5 | |
| meaning1-0.8.3-1 | Search by meaning step 1 with a real embedding service | 5 | glm, dashscope | `RealEmbeddingProbe` | about 36 | 0.03 | |
| meaning1-0.8.3-2 | The quality of a real embedding service's matches | 5 | glm, dashscope | `RealEmbeddingProbe` (numbers) | in step 5 | in step 5 | |
| meaning1-0.8.3-3 | Providers' batch limits | 5 | glm, dashscope | `RealEmbeddingProbe` (batches) | in step 5 | in step 5 | |
| meaning1-0.8.3-4 | With no similarity threshold, results nearly always fill 8 hits | 5 | glm, dashscope | `RealEmbeddingProbe` (scores) | in step 5 | in step 5 | |
| recaps-0.7.13-2 | A real model using the key points | 2 | default | `RealConversationProbe` (recap) | 2 | in step 2 | |
| replyq-0.6.37-1 | Reply quality step 1 and the stable start with providers other than DeepSeek | 8, 11 | anthropic; dashscope | `RunEvalRealTests` (eight scenarios); `RealStableStartProbe` | 25 + 4 | 0.25 + 0.14 | |
| failures-0.6.36-3 | A real service's error responses | 3 | default, claude-official, kimi, glm, dashscope | `RealFailuresProbe` | 4 billed, about 12 refused | 0.03 | |
| keys-0.6.35-4 | A real model's malformed output | 6 | default | `RealAnswerCaptureProbe`, `RealAnswersDrawnProbe` (formulas, tables) | 4 | in step 6 | |
| newbranch-0.6.32-3 | A real model answering in a branch made with 新建分支 (New branch) | 2 | default | `RealConversationProbe` (new branch) | 4 | in step 2 | |

24 items run in 11 steps; 11 are not run (9 not allowed in this round, 1 left to daily use, 1 with no service that can
show it).

## Not covered even by the steps that run

- The indicator's and the run status's look on screen (steps 1 and 10 give the data behind them).
- Embedding services other than GLM and Model Studio; DeepSeek and Kimi offer none.
- Reply quality on GPT-6 and the Chinese models: their prices are not known, and at the rate for unknown models the eight
  scenarios would cost about 1.20 USD on each.
- The stable start on Kimi and GLM: about 0.14 USD each at that rate; left out to keep room for retries.
