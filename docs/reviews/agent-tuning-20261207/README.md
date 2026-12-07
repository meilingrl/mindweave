# Agent tuning and real-service checks, 2026-12-07

0.8.x tuning (the owner, 2026-12-07: tuning happens in 0.8.x). Three parts: the capability presets on Chat Completions
against real services, the agent evaluation on deepseek-flash (docs/design/agent-loop.md §4 and §8), and MCP with real
servers (docs/design/mcp.md §5). The owner approved paid checks with no figure (2026-12-06); this work stayed under
US$5.

## Files

| File | What |
| --- | --- |
| [capability-checks.txt](capability-checks.txt) | What `RealChatCompletionsTests` saw per model: the image's colour, calls per reply, reasoning, tokens |
| [mcp-checks.txt](mcp-checks.txt) | What `RealMcpTests` saw: start times, tools, calls, and the real models' calls after a denial |
| [deepseek-flash.md](deepseek-flash.md) (and .json) | Full evaluation, run prompt 5 (before tuning) |
| [rerun-1.md](rerun-1.md), [rerun-2.md](rerun-2.md) (and .json) | The six scenarios that missed checks, twice more, run prompt 5 |
| [deepseek-flash-run6.md](deepseek-flash-run6.md) (and .json) | Full evaluation, run prompt 6 |
| [follow-up-fixed-1.md](follow-up-fixed-1.md) to [-6](follow-up-fixed-6.md) (and .json) | follow-up six times with the earlier-search fix |
| [deepseek-flash-final.md](deepseek-flash-final.md) (and .json) | Full evaluation with every change of parts 1–3 |
| [deepseek-flash-request-shape.md](deepseek-flash-request-shape.md) (and .json) | Full evaluation after the fixes of part 4 |

## Cost

At deepseek-flash's peak list price (US$0.30 in, 1.20 out per million tokens; cached input counted at full price, so an
upper bound): the four full evaluations 0.098, 0.099, 0.101 and 0.107, the reruns 0.043, the 13 single `attachment-short` runs 0.007, the
six follow-up runs 0.028. The capability checks on four services and the probes of the relay: at most about 0.05 at
generous prices for Kimi, GPT-6 and Qwen. The real-model MCP checks on three services: about 0.01. **About US$0.55 in
all.**

## 1. Capability presets on Chat Completions

`scripts/real-api.sh test <profile> RealChatCompletions` with `MINDWEAVE_REAL_API_IMAGES=1`: a 64×64 image as a base64
data URL, an image and a tool in one request with the reasoning handed back, two independent calls asked for at once
(streamed), and a whole run through the app.

| Profile | Image | Image + tool, reasoning handed back | Two calls in one streamed reply | Run |
| --- | --- | --- | --- | --- |
| deepseek-flash | yes | yes | yes | yes, reasoning handed back |
| kimi-k3.1-pro (base64 only) | yes | yes | yes | yes, reasoning handed back |
| gpt-6.1-sol, through the owner's relay | yes at 64×64; a 16×16 square was named at random | yes | yes | yes, no reasoning returned |
| qwen4-max, on a Model Studio workspace address | yes | yes | yes (`stream=true` with tools works) | yes, reasoning handed back |

Findings:

- **The presets treated a Model Studio workspace address as unknown**, so qwen4-max there had tools and images off although
  both work. Fixed: any https `*.aliyuncs.com` address whose path is `/compatible-mode/v1` gets the Model Studio prefill
  (`ModelCapabilitySettingsTests`).
- GPT-6 on Chat Completions was checked only through the relay, which takes tool calls there; OpenAI's own service has no
  key, so its preset (tools off on Chat Completions, as the documentation says) stays.
- The 16×16 test image was too small for GPT-6: the same bytes were called blue, white, lavender and grey, while 256×256
  and 64×64 were named right every time. The check images are now 64×64 in all three protocols' real tests.
- One Kimi request failed once with a TLS end of stream, and passed on rerun: the network, not the app.

## 2. Agent evaluation (deepseek-flash)

| Run | Run prompt | Checks | Scenarios fully passing | Answers complete | Cost |
| --- | --- | --- | --- | --- | --- |
| Before tuning | 5 | 79 / 86 | 15 / 21 | 21 / 21 | 0.098 |
| Run prompt 6 | 6 | 83 / 86 | 19 / 21 | 21 / 21 | 0.099 |
| Final, every change | 6 | 86 / 86 | 21 / 21 | 21 / 21 | 0.101 |

The final run's one limit reached is `limit-two`, whose limit is the point. Three times (the first, the final and the last run) the test host
ended with "crashed with exit code 0" after the report was written whole, so `scripts/real-api.sh eval` exits with 1; the
reports are complete. Not looked into.

The "before" and "run prompt 6" runs use the evaluation's checks as they were then; the two check fixes below would
have added 1 (two-readings) and 1 (no-info) to the first, and 1 (no-info) to the second.

**The to-dos of agent-loop.md §8 that waited for a real evaluation:**

- Attachment digests: `attachment-long` (6 / 6) and `tight-context` (4 / 4) passed in every full run. The digest is no
  longer cut off; those two answers take about 55 and 65 seconds to the first text, most of it the digest.
- Naming the attachment (run prompt 4): `attachment-short` named it in 5 of 8 runs with run prompt 5. **Run prompt 6**
  gives naming its own line with an example, in both languages: 8 of 8. Nothing else moved in the full run with it
  (tokens and time within a few percent).
- 0.8.7's scenario `conversations`: the model chose 检索会话 and cited it, 6 / 6 checks in every full run.

**Defects the evaluation found:**

- **A follow-up asked for approval to open a page the first question's search had found** (requirements §10.4.5, Q10: only
  this run's search results were free). It opened the address from the earlier answer's citation list or from the stored
  search result; the evaluation refuses every card, so the answer lacked the instruments the page lists. That happened in
  4 of 6 recorded runs (2026-11-27 twice, and twice here), in every one where the first question had not read the page.
  Proposed in requirements v0.59, confirmed by the owner on 2026-12-07, and built: addresses from this conversation's earlier search
  results and pages are free when the app shows them to the model again (an earlier answer's citation list, or what
  `search_attachments` shows of that material). With it, follow-up passed 6 of 6; in run 6 of those the model opened both
  pages without a card. Addresses the model writes itself still ask (`WebRunFlowTests`).
- **Two checks were stricter than the answers**: `two-readings` wanted "59" and the model wrote the precise "58.6 days"
  three times; `no-info` did not know "没查到", "没能找到" or "查不到", which two answers used to say plainly that nothing
  was found. Both checks fixed, each with the scripted answer changed first so the test failed.
- One-off misses that passed when run twice more: `summary-topic`, `summary-jumps`, `no-info`. No change.

## 3. MCP with real servers

`MINDWEAVE_REAL_MCP=1`, with the app's own timings (30 s to start, 60 s a call).

| Check | Result |
| --- | --- |
| `server-everything` through `npx`, empty npm cache | started in **26.9 s** of the 30 allowed (a hand timing gave 26.1 s; 49 MB downloaded); warm 5.3 s; 16 tools; `echo` answered |
| `server-filesystem` on a folder of its own | started in 5.2 s; 16 tools; `read_text_file` read the file. Its read-only tools default to the web read level (M5), so they follow the web switch (M8) |
| DeepWiki, Streamable HTTP (`https://mcp.deepwiki.com/mcp`) | 3 tools in 2.2 s; `read_wiki_structure` answered |
| DeepWiki, old SSE (`/sse`) | 410 Gone: SSE is retired there. No public SSE server was found, so the SSE fallback has no real check. The app shows the first request's 405, not the server's reason |
| A real model with `server-everything` (deepseek-flash, kimi-k3.1-pro, qwen4-max) | each called `everything__echo` and `everything__get-sum` by the names given; the side-effect call was denied; each answered without asking again and said the sum was its own, not the tool's |

**The 30-second start limit is too tight for a first `npx` start**: 27 s here on a fast connection, with the machine under
load. Proposed in requirements v0.59, confirmed by the owner on 2026-12-07, and built: a local command has 2 minutes to start; an
address keeps 30 seconds (`McpServerTests`).

## 4. Health-check fixes added to this line

Three rows the dispatcher gave this line on 2026-12-07, each with a test that failed before its fix:

- **ai-client-8** (low triage of 2026-11-12): Chat Completions sent a context summary as a `system` message in the middle of
  the conversation, which strict chat templates refuse (llama.cpp with `--jinja`, LM Studio, some vLLM templates). It now
  sends one system message, first: leading system turns are joined, and a later one goes before the text of the next
  question. Messages put a later one after the question; it now goes before it. Responses sends it as a developer
  message, which that protocol takes anywhere, and is unchanged.
- **requirements-6** (same triage): with a tight budget, the planner could summarize the branch's last exchange while the
  parent's older turns were still sent whole. It now summarizes the farthest first: the conversations above in chain
  order, then this one, each with its closed runs before its tail.
- **C2-3** (health check 0.7): the transport moved out of the Chat Completions adapter into `AiHttp`, with transport tests
  over all three protocols. Two of the three gaps were open and are closed: a 200 whose body is JSON fails with the
  relay's message in Messages and Responses too, and a refused output limit is sent once more within the stated limit
  (Anthropic's "65536 > 32000" form read as well). The third, an error body read without the first-byte limit, had been
  closed before. Left: listing models in a `ModelCatalog` of its own, which needs a glossary row in architecture §2.3
  first.

The first two change what the model is sent, so the evaluation ran again on them:

| Run | Checks | Scenarios fully passing | Answers complete | Cost |
| --- | --- | --- | --- | --- |
| Final, before these three | 86 / 86 | 21 / 21 | 21 / 21 | 0.101 |
| [After these three](deepseek-flash-request-shape.md) | 86 / 86 | 21 / 21 | 21 / 21 | 0.107 |

## Not covered

- OpenAI's own service (no key), SiliconFlow, `deepseek-chat`.
- Old SSE MCP servers; MCP servers that need a token; Windows.
- A strict local server (llama.cpp with `--jinja`, LM Studio) with a compressed branch: ai-client-8 is checked on the request
  body only.
- The evaluation ran on deepseek-flash only; the other models were checked on the capability and MCP checks.
