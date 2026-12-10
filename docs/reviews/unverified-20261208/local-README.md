# Local model servers: review, 2026-12-10

The checks of [local-results.md](local-results.md) were challenged by a second reader on 2026-12-10. The reader read
every row, every file in `local-output/`, the probe class `RealLocalServerTests` added on this branch (diff against
`0bb7a90`), and the product code the rows name. The reader started no server and sent no request to one. Where a claim
could be checked on disk (the model file, LM Studio's log), it was.

## Servers at the end

None is running. Checked again at 03:10 on 2026-12-10: `pgrep` finds no `ollama`, `llama-server`, `llmster` or LM Studio
process; nothing listens on ports 11434, 1234 or 8091; no build or test process of this worktree is left. Nothing starts at
login: no Homebrew service, no launch agent.

## What was installed

All of it was installed for this check, on 2026-12-09 and 2026-12-10. About 12 GB on disk in all.

| What | Version | Where | Size | How to remove |
| --- | --- | --- | --- | --- |
| Ollama (Homebrew formula `ollama`) | 0.40.21 | `/opt/homebrew/Cellar/ollama` | 72 MB, and 253 MB of `mlx` it pulled in | `brew uninstall ollama`, then `brew autoremove` (see the note below) |
| qwen3:4b (Q4_K_M), Ollama's model, and the key pair Ollama makes on first start | – | `~/.ollama` | 2.5 GB | `rm -rf ~/.ollama` |
| llama.cpp (Homebrew formula `llama.cpp`) | 1.1.1 (build 12977, commit 1579b0254) | `/opt/homebrew/Cellar/llama.cpp`, with `ggml` and `libomp` | 33 MB | `brew uninstall llama.cpp`, then `brew autoremove` |
| Qwen3.5-4B-Q4_K_M.gguf (unsloth/Qwen3.5-4B-GGUF), used by llama.cpp and LM Studio | sha256 `00fe7986…69ef11a4` (checked again by the reader) | `~/Library/Caches/mindweave-local-models/qwen3.5-4b/` | 2.74 GB | `rm -rf ~/Library/Caches/mindweave-local-models` |
| LM Studio (Homebrew cask `lm-studio`); its window was never opened | 0.4.30+2 | `/Applications/LM Studio.app` | 2.2 GB | `brew uninstall --cask lm-studio` |
| LM Studio's headless daemon `llmster`, its CLI `lms`, its llama.cpp runtime and other extensions | llmster 0.1.5-1, runtime 2.86.1 | `~/.lmstudio` (`extensions` 3.1 GB, `llmster` 607 MB, `bin/lms` 62 MB, server logs) | 4.3 GB | `rm -rf ~/.lmstudio` |
| Three lines in `~/.zshrc` that put `~/.lmstudio/bin` on the PATH | – | `~/.zshrc`, lines 21–23, "# Added by LM Studio CLI (lms)" | – | Delete the three lines |

Notes:

- `~/.lmstudio/models/unsloth/Qwen3.5-4B-GGUF/Qwen3.5-4B-Q4_K_M.gguf` is a symbolic link to the file in
  `~/Library/Caches`, so the model is on disk once.
- `brew install ollama` also installed or upgraded `mlx`, `mlx-c`, `python@3.15`, `openssl@4`, `sqlite`, `xz`, `zstd`,
  `lz4` and `ca-certificates` as its dependencies. Run `brew autoremove --dry-run` before `brew autoremove`: it lists every
  formula nothing needs any more, which may include ones that were there before.
- The `lms` CLI wrote the `~/.zshrc` lines at 02:28, though the installer ran with `LMS_NO_MODIFY_PATH=1`. The output file
  of agent-0.8.18-2 does not mention it. The lines are harmless: they only add a folder to the end of the PATH.

## Each item after the challenge

| Id | Recorded | After the challenge |
| --- | --- | --- |
| connections-0.6.42-2 | passed | holds |
| reasoning-0.8.21-2 | passed | holds (Ollama only) |
| reasoning-0.8.21-1 | passed | holds for what reaches the fold; the fold's look was not checked |
| responses-0.6.52-2 | passed | holds |
| protocols-ollama (extra, not an item) | passed | holds; one number in the row corrected |
| agent-0.8.18-1 | mixed | holds as mixed: the 0.8.18 fix passes; a second problem stops the branch |
| agent-0.8.18-2 | mixed | holds as mixed, as agent-0.8.18-1 |

**connections-0.6.42-2.** The probe calls the same service methods as the "Add a server on this computer" editor
(`ModelSettingsViewModel.cs:577` and `:632`), with no key. Then it saves the connection and runs a whole answer through
the product's services: `ChatHarness` registers the app's own application and infrastructure services, with the
product's `ProtocolChatClient` inside a recorder. The output shows the list, the description, 2 answer requests, 1 tool
call and the answer `1804`. The adapters add no `Authorization` header for an empty key (`ChatCompletionsClient.cs:273`,
`LocalModelDetails.Authorize`). One point to know: the context of 4,096 is the product's own constant
(`LocalModelDetails.OllamaDefaultContext`). It is not read from the server. Ollama's log in the output shows
`n_ctx_slot = 4096`, so the constant matched Ollama 0.40.21 on this Mac. Not exercised: LM Studio's description path
(`GET /api/v0/models/{id}`). agent-0.8.18-2 declared its window by hand.

**reasoning-0.8.21-2.** The request body is built by the product's `ChatCompletionsClient`. The probe puts the turns
together itself, but in the shape the run builds (`AnswerRunner.Run.cs:351`: tool calls, reasoning and its field). The
body on the wire carries `reasoning` on the assistant message. Ollama answered HTTP 200 and the reply was `1804`. The
connections run sent the same kind of request through the run itself, and it completed. The run also shows the 0.8.21
reading fix on a real server: Ollama's reasoning came in `reasoning`, not `reasoning_content`. What it cannot show: whether
Ollama gives the returned reasoning to the model. OpenRouter (reasoning-0.8.21-3) was not checked.

**reasoning-0.8.21-1.** The answer went through the product's services. The probe watched the answer in progress
(`LiveAnswer`), which is what the fold reads (`MessageItemViewModel.cs:608`). The output matches the row: Waiting >
Thinking > Writing > Done, 4,640 characters of reasoning while the text was still empty, no reasoning left at the end, and
none of three reasoning sentences in the saved answer. The fold drawn in a real window was not looked at.

**responses-0.6.52-2.** This is the existing `RealResponsesTests`, unchanged, with the variables set directly and an empty
key. Its gate takes an empty key, and `ResponsesClient` sends no `Authorization` header for one (`ResponsesClient.cs:148`).
The tool run asserts that the answer completed, the tool was called, `1804` came back and the thinking was handed back.
Ollama's log in the output shows three `POST /v1/responses`, all HTTP 200. Their times fit the two tests' durations.

**protocols-ollama.** Each protocol went through the product's own adapter. Ollama's log shows HTTP 200 on
`/v1/chat/completions`, `/v1/responses` and `/v1/messages`. The code confirms the protocol the product picks: the Ollama
preset names none, so `ProviderPreset.Protocol` keeps its default `ChatCompletions`, and the editor takes the preset's
protocol (`ModelSettingsViewModel.cs:745`). Correction: the row says qwen3:4b used "2,199 to 4,292 output tokens" on the
five-word greeting. Messages used 474, so the range is 474 to 4,292. This probe answers no `STATUS.md` item.

**agent-0.8.18-1 (llama.cpp).** The template part holds. A handler under the product's adapters captured every request on
the wire. In runs 2, 3 and 4 that was 20, 27 and 18 requests, all HTTP 200, none with a system message after the first.
Run 4 had 4 answers with a summary in the middle before the adapter, one of them also with tool steps; run 3 had 7 and 6.
The control sent the product's own turns of one such request in the shape used before 0.8.18. It got HTTP 500 with the
template's error. The control is hand-written on purpose: it is the old shape. The reader checked that the model file
holds the template text "System message must be at the beginning." and that its sha256 matches. The long branch still
stopped with reasoning on: see finding 1. Run 4 passed with two changes on the server side, reasoning off and Qwen's
sampling. So it shows the template fix, not the server's defaults. Two small corrections, which do not change the result:
"83 requests in the 4 runs" cannot be checked, since run 1's count is not in the output (runs 2 to 4 make 65); and besides
the 3 empty summaries of run 3, a fourth came back cut off with 483 characters.

**agent-0.8.18-2 (LM Studio).** The template part holds, as on llama.cpp. All 30 requests got HTTP 200, and none had a
system message after the first. The reader checked LM Studio's log (`~/.lmstudio/server-logs/2026-12/2026-12-10.1.log`).
It has 32 chat-completion requests, and only 2 template error lines. Both are at 02:29:29, from the manual control. The
probe's own control did not run, because it comes after the failed completion check. The manual control is a short
hand-written conversation, not the product's turns. It still shows that LM Studio refuses a system message after the
first. The model calling `search_attachments` 7 times is the model's doing: the first request offered only `lookup_year`,
and the attachment search appeared once earlier tool results existed, as designed. The run's limit ended the loop. Not
run: LM Studio with reasoning off.

## The probes

- **Style.** `RealLocalServerTests` follows `RealChatCompletionsTests` and `RealResponsesTests`: category `RealApi`, a gate
  on the environment with `Assert.SkipWhen`, lines reported to `MINDWEAVE_REAL_REPORT`, a `lookup_year` tool and a recorder.
  Its gate also needs an address on this machine, so the class never reaches a remote or paid service.
- **The product's own requests.** Every probe sends through the product's adapters. Three go through the product's
  services. The parts built by hand are the turns of reasoning-0.8.21-2, in the run's own shape, and the two controls, on
  purpose.
- **Restraint.** Four probes make 1 to 6 requests each. The long-branch probe is the heavy one: 9 questions, 18 to 30
  requests, 5 to 25 minutes. That is what it takes to put summaries in the middle of a branch.
- **The code that ran.** The Ollama rows ran the class as of `00766ca`. Later, only how refused responses are recorded
  changed. The llama.cpp runs 3 and 4 and the LM Studio run used `9df3cdf`, which differs from `HEAD` only in two doc
  comments. That is why the stack traces say line 285 where `HEAD` has 287.
- **Two weaknesses, left as they are**, so that the outputs match the committed code:
  - The long-branch probe checks that every answer completed before it checks the wire and runs its control. A server
    whose answers fail for another reason, as LM Studio did, never gets the control. Checking the wire and running the
    control first would keep the template check apart from finding 1.
  - `Which_protocols_the_server_speaks` serves no item. Its result stays in `local-output/protocols-ollama.txt`.
- `scripts/real-api.sh test <profile>` with no test name runs every `RealApi` test. With a profile on this machine that
  includes the 25-minute probe. That needs a local profile with a saved key, so it is unlikely.

## What can leave "Not verified yet" at merge

| `STATUS.md` line | Part | At merge |
| --- | --- | --- |
| Several connections (0.6.42) | a real local server | leaves (Ollama on this Mac). "You try Ollama on Windows" stays, with "on Windows" |
| Responses (0.6.52) | tool calls on a local Ollama | leaves, with its parenthesis |
| Reasoning field (0.8.21) | whether Ollama accepts reasoning sent back with tool calls | Ollama leaves; OpenRouter stays |
| Reasoning field (0.8.21) | the thinking fold with a real Ollama model | may leave once you agree: what the fold shows came from a real Ollama stream. Its look with a real reasoning model stays in the open line "reasoning and run status (with a reasoning model)" |
| Agent tuning (0.8.18) | a strict local server (llama.cpp, LM Studio) with a long branch | the 0.8.18 fix holds on both, so the part can leave. Finding 1 takes its place as an open problem. You decide |

The lines would then read:

- Responses (0.6.52): images; OpenAI's own service.
- Several connections (0.6.42): on Windows, including your Ollama try there; Messages beyond three real checks; a real window.
- Reasoning field (0.8.21): whether OpenRouter accepts reasoning sent back with tool calls.
- Agent tuning (0.8.18): the format check on Windows.

## Findings for the owner

1. **A local reasoning model can spend a background request's whole output limit on reasoning.** Then the request comes
   back with reasoning and no text, cut off at its limit. Seen with Qwen3.5-4B on llama.cpp and on LM Studio, both with
   their defaults (reasoning on):
   - All 4 title requests of the two runs that report them came back empty, at 1,024 tokens. A failed title leaves the
     conversation without one.
   - 6 of their 12 context summaries came back empty, at 3,760 to 4,522 tokens, and one more was cut off. A summary is
     asked for twice. When neither try comes back complete, the answer fails with CompressionFailed: 2 of 9 answers on
     llama.cpp, 1 of 9 on LM Studio, and 1 more in llama.cpp's run 2.
   - With reasoning off, on llama.cpp, all 10 answers, 6 summaries and 2 titles completed.

   This is the same kind of problem the title limit was raised for on 2026-10-26, from 64 to 1,024
   (`ConversationTitler.cs:27`). The Chat Completions adapter sends nothing that turns reasoning off. Other background
   requests have fixed limits in the same range: workspace names 1,024, recaps and recommendations 1,536, link suggestions
   2,048. They were not exercised.

   Not measured:
   - The server's real window. The probe declared 8,000 of 16,384, and a summary's limit is the room the window leaves
     (`ContextCompressor.SummaryOutputCap`).
   - Ollama. qwen3:4b reasons by default too, and the product takes Ollama's default context as 4,096, which leaves even
     less room.

   Ways forward, for you to choose:
   - (a) When a title or summary comes back cut off with reasoning and no text, ask once more with a larger limit,
     within the window.
   - (b) Ask a local server to skip reasoning for background requests. llama.cpp's server reads `chat_template_kwargs`
     per request (`{"enable_thinking": false}` for Qwen templates). Whether LM Studio and Ollama's `/v1` take the same is
     not checked.
   - (c) Today's workaround: the model for background work (0.6.42) can send titles and compression to a model that does
     not reason.
2. **The install changed `~/.zshrc`.** See "What was installed".
3. **Two small inaccuracies in `local-results.md`** (protocols-ollama, agent-0.8.18-1) are corrected above. Neither changes
   a result.

## Questions for you

1. May "the thinking fold with a real Ollama model" leave the list, with its look staying in "reasoning and run status
   (with a reasoning model)"?
2. May the 0.8.18 line leave, with finding 1 recorded in its place? For finding 1: fix it now (way a, b or both), or
   record it only?
3. At merge, keep `RealLocalServerTests` as it is? Or drop `Which_protocols_the_server_speaks` and have the long-branch
   probe check the wire and run its control before it checks completion? Both are test changes only.
4. Keep the servers and models (about 12 GB) for later checks, or remove them now, with the commands above, along with the
   `~/.zshrc` lines?
5. Optional: check LM Studio with reasoning off, to mirror llama.cpp's run 4? It needs the LM Studio window once.
