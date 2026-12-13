# Real AI and embedding services (group 3), 2026-12-10

The 35 items of group 3 in [items.md](items.md): for each, the command or the place in the app that shows it, roughly
how many requests it takes, and which profile. **Nothing here was run:** you have not given a budget for this round.

## How the commands work

`scripts/real-api.sh` runs the opt-in tests in `Category=RealApi` against one profile. The key stays in the login
keychain and reaches only the test process.

- `scripts/real-api.sh test <profile> <name>` runs the real tests whose full name contains `<name>`. A test whose
  profile has the wrong protocol skips itself.
- `scripts/real-api.sh eval <profile> <ids>` runs scenarios of the agent evaluation against a fake web, so no search
  credits. `compare` runs the previous and current prompts side by side: twice the requests. Set
  `MINDWEAVE_RUN_EVAL_PRICES=in,out` and `MINDWEAVE_RUN_EVAL_BUDGET=<USD>` to cap the cost; the run then stops before a
  step that could pass it.
- "In the app" means the real app with that service as its connection, best in a fresh data folder as in
  [hand-test-mac.md](hand-test-mac.md). These are things only a person reading the screen can judge.

## The profiles on this Mac

`scripts/real-api.sh list` shows: `default` (deepseek-flash), `kimi` (kimi-k3.1-pro), `glm` (glm-5.3), `dashscope`
(qwen4-max), `openai` (gpt-6.1-sol through your relay), `anthropic` (claude-sonnet-5-5 through your relay) and
`claude-official` (claude-opus-5-5 at api.anthropic.com).

Gaps found while writing this:

- **No profile has protocol `messages` or `responses`.** Only `dashscope` names its protocol; the others run as Chat
  Completions. The Messages and cache tests skip unless the profile says `messages`. Add the line
  `MINDWEAVE_REAL_API_PROTOCOL=messages` to `~/.config/mindweave-dev/claude-auto/claude-official.env` (and to
  `anthropic.env` for the relay), or make a second profile with `scripts/real-api.sh configure <name>`.
- **Profiles that do not exist yet:** a local Ollama (`http://localhost:11434/v1`), LM Studio
  (`http://localhost:1234/v1`) and llama.cpp (`http://localhost:8080/v1`), each needing the server installed, which is
  yours to allow; OpenRouter; OpenAI's own service (no key); a Responses service that takes images. Make each with
  `scripts/real-api.sh configure <name>`.
- **No real test exists for search by meaning.** There is no RealApi test for embeddings; those items are in the app.

## Known costs

On deepseek-flash at its peak list price (cached input counted at full price, so an upper bound): a full `eval` of 21
scenarios is 65 requests and about USD 0.10; a `compare` with the judge about USD 0.19
([reply-quality-20261127](../reply-quality-20261127/README.md), [agent-tuning-20261207](../agent-tuning-20261207/README.md)).
The other services were not priced here; use `MINDWEAVE_RUN_EVAL_PRICES` with their list prices and a budget.

## The items

| Id | What shows it | Command or place | Requests | Profile |
| --- | --- | --- | --- | --- |
| model-1 | The generating indicator's stages against a real stream: a slow first token, pauses | In the app: three questions, one with a tool step (ask about an earlier conversation) | 3 to 6 | `default`, and one slower service (`kimi`) |
| model-2 | The thinking fold filling while a reasoning model answers | In the app: two questions; watch 思考过程 (Thinking) while the answer streams | 2 | `default`, `kimi` or `dashscope` (all three returned reasoning, agent-tuning §1) |
| model-5 | The run status line during a real run | In the app: a question that makes a tool step ("What did I ask about X before?") | 2 to 4 | the same reasoning profile |
| model-3 | Whether a provider takes the set output limit, and how a real answer stops at it | In the app: set the connection's output limit low (for example 300) and ask for a long answer; per service | 1 per service | every profile you use |
| import-0.6.18-4 | How a real model reads imported turns | In the app: continue an imported conversation (check 12 of [hand-test-mac.md](hand-test-mac.md)) and ask about its content | 1 to 2 | `default` |
| 0.6.10-1 | A real model choosing 检索附件 (search attachments) to read the rest of a long result | `scripts/real-api.sh eval default long-page,attachment-long` is the nearest; in the app, a question about a detail deep in a long page whose address you paste, worded so the passages miss it | about 6 (eval); 2 to 3 (app) | `default` |
| uipoints-0.5.11-2 | A real model's tool steps while the page stays still | In the app: a question that makes tool steps, with the page scrolled to an earlier answer | 2 to 4 | `default` |
| network-0.6.0-3 | Link suggestions after the prompts changed | `scripts/real-api.sh test default Link_suggestions`. **Likely met:** passed on Claude's API on 2026-11-27, after the prompts last changed | 1 | `default` or `claude-official` |
| network-0.6.0-4 | Recommended nodes counted by conversations | `scripts/real-api.sh test default Recommended_nodes` shows the answer to the request; the extra request when a workspace moves up a tier is only in the app, over time | about 8 | `default` |
| responses-0.6.52-1 | Images over Responses | `MINDWEAVE_REAL_API_IMAGES=1 scripts/real-api.sh test <profile> RealResponses`, with a Responses service that keeps images; your relay strips them | about 5 | a new Responses profile (OpenAI's own service) |
| responses-0.6.52-2 | Tool calls over Responses on a local Ollama | `scripts/real-api.sh test ollama-responses RealResponses`, with a model that makes tool calls (deepseek-r1:1.5b makes none); free | about 5 | a new `ollama-responses` profile, protocol `responses` |
| responses-0.6.52-3 | OpenAI's own service | `scripts/real-api.sh test openai-official RealResponses` and `RealChatCompletions` | about 10 | a new profile at `https://api.openai.com/v1`; needs a key |
| cache-0.6.47-1 | Cache points through a long run | `scripts/real-api.sh eval claude-official follow-up,attachment-long,tight-context`; the report gives the input read from the cache | about 12 | `claude-official` with protocol `messages` |
| cache-0.6.47-2 | The 5-minute cache lifetime | In the app: a Messages connection with the lifetime set to 5 minutes; ask, ask again within 5 minutes, then after 6; Settings › Diagnostics shows the cached input of each | 3 | `claude-official` with protocol `messages` |
| connections-0.6.42-2 | A real local server on this Mac | In the app: "Add a server on this computer" lists the models; then `scripts/real-api.sh test ollama RealChatCompletions` and `RealApiTests`; free | about 30 | a new `ollama` (or `lmstudio`) profile; installing the server is yours to allow |
| connections-0.6.42-4 | Messages beyond three real checks | `scripts/real-api.sh test claude-official RealMessages`, then `RealApiTests` over Messages; listing a relay that is not api.anthropic.com: `scripts/real-api.sh test anthropic The_service_lists_models` | about 8, about 25, 1 | `claude-official` and `anthropic`, both with protocol `messages` |
| passages-0.6.39-4 | Long-page passages with models other than deepseek-flash | `scripts/real-api.sh eval <profile> long-page` per profile | 2 to 4 each | `kimi`, `glm`, `dashscope`, `claude-official`, `openai` |
| note-0.6.38-2 | A real model following the personal note and the summary titles | Summary titles: `scripts/real-api.sh eval default summary-topic`. The note: in the app, write a note ("answer in at most 80 words") and ask three questions | about 3; 3 | `default` |
| reasoning-0.8.21-1 | The thinking fold with a real Ollama model | In the app with an Ollama reasoning model; free | 2 | `ollama` |
| reasoning-0.8.21-2 | Ollama taking reasoning sent back with tool calls | `scripts/real-api.sh test ollama A_run_calls_a_tool`, with a model that reasons and calls tools; free | about 3 | `ollama` |
| reasoning-0.8.21-3 | OpenRouter taking reasoning sent back with tool calls | `scripts/real-api.sh test openrouter A_run_calls_a_tool`, with a reasoning model | about 3 | a new `openrouter` profile; needs a key |
| agent-0.8.18-1 | llama.cpp with `--jinja` and a long branch | Start `llama-server --jinja -m <model.gguf>`; `scripts/real-api.sh test llamacpp A_branch_question`; then in the app, a branch deep in a long conversation; free | 1 to 2, then 2 | a new `llamacpp` profile; installing it is yours to allow |
| agent-0.8.18-2 | LM Studio with a long branch | The same with LM Studio's server: `scripts/real-api.sh test lmstudio A_branch_question`, then the app; free | 1 to 2, then 2 | a new `lmstudio` profile |
| extend-0.8.14-2 | 延伸 (Extend) with a real model | In the app on a trial copy of your data: select a dot with a summary or recap in the summary network and click 延伸; read the up to 3 recommended nodes | 1 to 2 | your daily connection |
| charts-0.8.12-3 | A real model writing Mermaid | In the app: ask for five charts of different kinds; count how many are drawn and how many fall back to text | 5 per profile | `default`, then others you use |
| meaning2-0.8.6-1 | Search by meaning step 2 with a real embedding service | In the app: add a connection of kind Embedding model, choose it under "Search by meaning", let the index build, then type in the network's search box and press Enter for passages | one per batch of the index, then one per search | a service with embeddings (DashScope, GLM or OpenAI), or Ollama `bge-m3` on this computer, free |
| meaning1-0.8.3-1 | Search by meaning step 1 with a real embedding service | The same setting; then ask questions that make the model use 检索总结 (search summaries) and 检索附件 (search attachments): the step details say meaning was used | as above, plus 2 to 3 questions | as above |
| meaning1-0.8.3-2 | The quality of a real service's matches, as numbers | No command: it needs a fixed set of parts with known relevant ones and a new opt-in test that reports the hit rate | one per batch | as above |
| meaning1-0.8.3-3 | Providers' batch limits | In the app: index a large workspace (a trial copy of your data) per provider; a refused batch shows on the diagnostics page | one per batch | each embedding service |
| meaning1-0.8.3-4 | With no threshold, results nearly always fill 8 hits | In the app: five passage searches on topics the workspace does not hold; count the hits and how many are unrelated | 5 | as above |
| recaps-0.7.13-2 | A real model using the key points of recaps | In the app on a trial copy of your data (`scripts/daily.sh trial`), the Try line of 0.7.13: ask one step further on a recapped topic | 2 | your daily connection |
| replyq-0.6.37-1 | Reply quality and the stable start with other providers | `scripts/real-api.sh compare <profile>`; the report gives checks, cache share and cost | about 130 each; about 55 more with `MINDWEAVE_RUN_EVAL_JUDGE=1` | `kimi`, `glm`, `dashscope`, `claude-official`, `openai` |
| failures-0.6.36-3 | A real service's error responses, and which send a request ID | In the app: per service, a wrong key, then a model name that does not exist, each with 测试连接 (Test connection) and a question; read the failure block's Details | 2 to 4 per service, refused and normally not billed | every profile you use |
| keys-0.6.35-4 | A real model's malformed output | Daily use; or in the app, ask for answers heavy in formulas and tables and note any that turn to plain text under a note | 5 | `default` |
| newbranch-0.6.32-3 | A real model answering in a branch made with 新建分支 | In the app: 新建分支 at a conversation's end and a follow-up (check 30 of [hand-test-mac.md](hand-test-mac.md)) | 1 to 2 | `default` |

## What a first budget could cover

The cheapest round, all on `default` and in the app, takes model-1, model-2, model-5, model-3, import-0.6.18-4,
uipoints-0.5.11-2, charts-0.8.12-3, note-0.6.38-2, keys-0.6.35-4, newbranch-0.6.32-3 and
failures-0.6.36-3: about 40 short requests, a few cents, and most of them fit inside the Mac hand test. The local servers
are free once installed. The costly ones are `compare` on five services (about 650 requests) and the embedding items,
which index a whole workspace.
