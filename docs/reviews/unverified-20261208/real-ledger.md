# Real-service checks: the cost ledger, 2026-12-09

You approved at most 2 USD for real AI and embedding calls in this round. No step starts that could take the running
total past 1.80 USD. Each row is written after its step, from the tokens the service reported, at the prices of
[real-plan.md](real-plan.md). Refused requests are counted as requests at no cost.

| Step | Profile | Model | Requests | Input tokens | Output tokens | Price used | Cost USD | Running total |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 1 | default | deepseek-flash | 4 | 2,823 | 1,825 | 0.30 / 1.20 | 0.0030 | 0.0030 |
| 2 | default | deepseek-flash | 17 (14 reported; about 3 in a first personal-note run whose test stopped before it read the counts, estimated high at 2,000 in / 1,500 out; 2 cases failed at the TLS handshake before any request, not billed) | 10,955 | 5,029 | 0.30 / 1.20 | 0.0093 | 0.0123 |
| 3 | default | deepseek-flash | 5 (2 refused) | 588 | 532 | 0.30 / 1.20 | 0.0008 | 0.0131 |
| 3 | claude-official, kimi, glm, dashscope | claude-opus-5-5, kimi-k3.1-pro, glm-5.3, qwen4-max | 11, all refused (HTTP 401, 400 or 404) | 0 | 0 | — | 0.0000 | 0.0131 |
| 4 | default | deepseek-flash | 10 (2 reported by the probe; the two existing RealApiTests cases, about 8 requests, do not print tokens, so estimated high at 8,000 in / 7,000 out) | 9,352 | 8,065 | 0.30 / 1.20 | 0.0125 | 0.0256 |
| 5 | glm | embedding-3 | 24 | 3,110 | 0 | 1.00 / — | 0.0031 | 0.0287 |
| 5 | dashscope | text-embedding-v4 | 24 (1 refused) | 2,249 | 0 | 1.00 / — | 0.0022 | 0.0309 |
| 6 | default | deepseek-flash | 14 (the drawing half made none) | 13,029 | 11,940 | 0.30 / 1.20 | 0.0182 | 0.0491 |
| 7 | default | deepseek-flash | 10 | 33,215 | 1,789 | 0.30 / 1.20 | 0.0121 | 0.0612 |
| 8 | anthropic (relay, chat_completions) | claude-sonnet-5-5 | 11, all refused (HTTP 403 GROUP_DELETED), 10 in the run and 1 in a retry | 0 | 0 | 3.00 / 15.00 | 0.0000 | 0.0612 |
| 9 | claude-official (messages) | claude-opus-5-5 | 1, refused (HTTP 401) | 0 | 0 | 4.00 / 20.00 | 0.0000 | 0.0612 |
| 10 | anthropic (relay; messages, then chat_completions for the model list) | claude-sonnet-5-5 | 3, all refused (HTTP 404 twice over Messages, HTTP 403 for the model list) | 0 | 0 | 3.00 / 15.00 | 0.0000 | 0.0612 |
| 11 | dashscope | qwen4-max | 4 | 1,216 | 639 | 15.00 / 75.00 (unknown-model rate) | 0.0662 | 0.1274 |

Total spent in this round: **0.13 USD** of the 2 USD approved (estimated 0.88 in the plan). Steps 8, 9 and 10 cost nothing:
every request was refused, the relay's key with HTTP 403 GROUP_DELETED and claude-official's with HTTP 401.

## Round 2 (2026-12-12)

The owner approved running steps 8, 9 and 10 again on 2026-12-12, within the same 2 USD, with a cap of 0.80 USD for this
round. The relay profile `anthropic` now names claude-opus-5-5, so the relay is priced at 1.5 times Opus 5.5's list price:
6.00 / 30.00. claude-official is at the plan's prices: input 4.00, cache writes 5.00, output 20.00, cache reads counted at
4.00. Rows marked "estimated" come from tests that print no token counts (a passing test's messages are hidden by the
console logger); they are set high.

| Step | Profile | Model | Requests | Input tokens | Output tokens | Price used | Cost USD | Running total |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| — | claude-official | claude-opus-5-5 | The owner's own check before this round (`Workspace_names`, passed), as the owner reported it | — | — | 4.00 / 20.00 | about 0.0100 | 0.1374 |
| 0 | anthropic (relay; Messages, then the model list) | claude-opus-5-5 | 3: 1 refused (HTTP 404 at the address without `/v1`), the model list (not a generation), and 1 streamed answer at `/v1` (estimated) | 100 | 800 | 6.00 / 30.00 | 0.0246 | 0.1620 |
| 8 | anthropic (relay, chat_completions) | claude-opus-5-5 | 13 (5 of the 8 scenarios; stopped at the evaluation's cap of 0.40) | 23,574 (2,103 read from the cache, counted at the full price) | 7,780 | 6.00 / 30.00 | 0.3748 | 0.5368 |
| 9 | claude-official (messages) | claude-opus-5-5 | 4 in 2 runs: 2 billed, 2 refused (HTTP 400, F13) | 2,590 (2,582 written to the cache) | 146 | 4.00 / 20.00; writes 5.00 | 0.0159 | 0.5527 |
| 10 | claude-official (messages) | claude-opus-5-5 | about 18 in 6 tests (estimated) | 22,000 | 7,000 | 4.00 / 20.00 | 0.2280 | 0.7807 |
| Round 2, F13 fix | claude-official (messages) | claude-opus-5-5 | 4 in 2 runs of a first draft of the cause check (passed without the fix: the model wrote no thinking, so it showed nothing; the second run only to read its result; no token counts, estimated high) | 10,000 | 800 | 4.00 / 20.00 | 0.0560 | 0.8367 |
| Round 2, F13 fix | claude-official (messages) | claude-opus-5-5 | 2: `RealThinkingBindingProbe` without the fix, caching off; 1 billed, 1 refused (HTTP 400, the F13 message) | 1,295 | 211 | 4.00 / 20.00 | 0.0094 | 0.8461 |
| Round 2, F13 fix | claude-official (messages) | claude-opus-5-5 | 3: `RealThinkingBindingProbe` with the fix, passed | 11,262 | 796 | 4.00 / 20.00 | 0.0610 | 0.9071 |
| Round 2, F13 fix | claude-official (messages) | claude-opus-5-5 | 5: `RealCacheRunProbe` with the fix; requests 2 and 3 passed; the closing answer was cut at the probe's 1,024 output tokens twice, so the 6-minute part did not run | 27,229 (11,887 read from the cache, counted at the full price; 8,191 written) | 2,237 | 4.00 / 20.00; writes 5.00 | 0.1618 | 1.0689 |
| Round 2, step 9 after the fix | claude-official (messages) | claude-opus-5-5 | 7: `RealCacheRunProbe` at the fix (6921c65), passed; its report was not saved, so its tokens are taken from the run below | 24,181 (estimated) | 4,385 (estimated) | 4.00 / 20.00; writes 5.00 | 0.1957 | 1.2646 |
| Round 2, step 9 after the fix | claude-official (messages) | claude-opus-5-5 | 7: `RealCacheRunProbe` again with its report saved, passed | 24,181 (12,669 read from the cache, counted at the full price; 11,288 written) | 4,385 | 4.00 / 20.00; writes 5.00 | 0.1957 | 1.4603 |

Spent in round 2: **0.64 USD** of the round's 0.80 (0.6433 without the owner's own check). Total spent of the 2 USD
approved: **0.78 USD**. 1.22 USD is left.

The F13 fix (2026-12-12, cap 0.30): **0.29 USD** (0.2882, of which 0.0560 estimated). Total spent of the 2 USD approved:
**1.07 USD**. 0.93 USD is left.

Step 9 after the F13 fix (2026-12-12): **0.39 USD** in two runs, the first estimated. Total spent of the 2 USD approved:
**1.46 USD**. 0.54 USD is left.
