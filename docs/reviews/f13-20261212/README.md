# F13: thinking refused in a run on Messages (2026-12-12)

The defect is recorded in [real-README.md](../unverified-20261208/real-README.md), round 2, F13. The owner approved the fix
on 2026-12-12 ("Yes, fix both"). Branch `task/cache-thinking`, from 0.9.17.

## The cause

Claude binds each thinking block to the conversation it was written in: the system prompt, the tools, and every message
before it. Thinking blocks in those messages and cache marks do not count. If the request sends the block back after any
of those changed, the service refuses it with HTTP 400: "Invalid `signature` in `thinking` block. The block is bound to
a different conversation." On claude-opus-5-5 the check applies to accounts created on or after 2026-08-31, and
claude-official is one of them.

A run changes the conversation on purpose:

- **检索附件 joins.** Once a result is not sent whole, `search_attachments` is added to the tools, and the instructions
  gain its line (requirements §10.4.4). This is the F13 case.
- **A tool is withdrawn.** A tool that errors 3 times in a row is no longer offered.
- **A result is shrunk to one line** when room runs short (L7). This edits an earlier message.

The Messages adapter sent every thinking block back unchanged, so the request after such a change was refused.

Prompt caching was not the cause. `RealCacheRunProbe` hit F13 because its ledger volumes had 75 entries. That is about
2,210 tokens by the app's estimate, over the 2,000-token cut, although the probe's comment says they stay under it. So
the first volume was cut and 检索附件 joined in request 2. RealMessagesTests passed because its result is short.

### How it was established

1. **The request bodies offline.** A stand-in Messages service recorded the bodies of a run that uses the probe's
   75-entry volume. Request 1 and request 2 had the same `messages[0]`. The `system` text differed by the
   search_attachments line, and `tools` differed by search_attachments. `cache_control` was the same on both, and
   nothing was put on a thinking block.
2. **The service's check, offline.** The stand-in binds each signature it hands out to the request's system text, tools
   and messages, without thinking blocks or cache marks, as the service does. It refuses a block sent back into a
   different conversation, with the service's message. The probe's case failed there at request 2 with
   `messages.1.content.0`, the same index as the real failure. A withdrawn tool failed the same way at request 4. A
   control run in which nothing changed passed.
3. **The real service, caching off.** `RealThinkingBindingProbe` asks the probe's question with at most two requests
   and prompt caching off. Without the fix, request 2 was refused with the F13 message. The log line said
   "检索附件 joined True; thinking carried into request 2 True".

Other candidates were checked and ruled out:

- **cache_control on a thinking block.** A mark goes only on a turn's last block. That block is a `tool_use` or a text
  block, never thinking.
- **The note or a date moving between requests.** `messages[0]` was identical in both requests.
- **Changes to the thinking text or signature.** Blocks go back exactly as they were streamed, and `redacted_thinking`
  blocks go back as they came. A changed signature would also give a different error, one without "bound to a
  different conversation".

## The fix

Commit `9392c22`. With the thinking of each reply, the Messages adapter now keeps a SHA-256 digest of the conversation
its request carried. The digest covers the system text, the tools, and the messages without thinking blocks, cache marks
or the adapter's own tags. It is kept in `ReasoningState` as `{"conversation": …, "blocks": [...]}`, in memory and only
for the run, as before.

When it builds a request, the adapter compares each block's digest with the conversation that now stands before that
block. It leaves out every thinking block up to the last one that no longer matches. Only a leading run of blocks may be
left out, because the service also checks each block against the one before it. Later blocks still go back. A reasoning
state with no digest (a plain list) goes back as before.

This one rule covers all three causes above, and any later change to the start of a run. The digest holds nothing of the
conversation's content.

What the model loses: after such a change, it goes on without the thinking it wrote before the change. The prompt
cache is lost at that point anyway, because tools and instructions stand first.

The rule is stated in [runs-and-tools.md](../../design/runs-and-tools.md) §3 and in the failure cases of
[ask-anywhere.md](../../design/ask-anywhere.md), caching step 3 (commit `05a925b`). These are descriptions of what the
code does, not rule changes. Architecture §7.5 ("sends reasoning back only to the model that produced it"), R8 and D-052
stand as they are, so nothing goes to the owner as a proposal.

## The tests

- `MessagesThinkingBindingTests` (commit `83beb03`): the real store, runner, tools and Messages adapter, against the
  stand-in service described above.
  - `A_run_whose_result_is_cut_answers_after_检索附件_joins`: failed without the fix (HTTP 400 at
    `messages.1.content.0`) and passes with it.
  - `A_run_answers_after_a_tool_is_withdrawn`: failed without the fix (HTTP 400 at request 4) and passes with it.
  - `Control_thinking_goes_back_when_nothing_before_it_changed`: passed before and after the fix, so the stand-in
    refuses only real changes.
- `MessagesClientTests.Thinking_written_before_the_tools_changed_is_left_out_and_later_thinking_goes_back` (commit
  `9392c22`): the leading-run rule on the request body. A block from before the tools changed goes; one written after
  stays; neither stays once the tools change back. No adapter tag reaches the body.
- `MessagesClientTests.Tool_calls_come_whole_with_the_thinking_that_led_to_them`: now also checks that the digest kept
  with the thinking is the digest of the request that was sent.
- `RealThinkingBindingProbe` (new, real, about 0.02 to 0.06 USD): the F13 case against the real service with caching
  off. It is skipped as inconclusive when the model writes no thinking before its call.
- `RealCacheRunProbe`: its volumes are now 60 entries (about 1,770 tokens), so they are sent whole, as its comment says.
  Its output limit is now 4,096 (commit `f321b29`; see below). The ledger tool both probes use is `RealProbe.LedgerTool`.

The first full suite found two rule tests that the change broke, and commit `b4fdcf7` fixes both.
`StoredNamesTests` reads every string constant whose name ends in "Key" as a preference key. The reasoning state is never
stored, so its field-name constants now end in "Field". `SharedStepTests` asked for the ledger tool to move to a shared
file.

## Real calls and spend

All runs used claude-official, claude-opus-5-5, at the round's prices: input 4.00, cache writes 5.00, output 20.00 per
million tokens, with cache reads counted at the full input price. The rows are in
[real-ledger.md](../unverified-20261208/real-ledger.md), round 2, as "Round 2, F13 fix".

| Run | Result | Cost USD |
| --- | --- | --- |
| A first draft of the cause check in RealMessagesTests, 2 runs, without the fix | Passed. The model wrote no thinking before its call, so the runs showed nothing. The draft was dropped. No token counts were printed, so the cost is estimated high. | 0.0560 |
| `RealThinkingBindingProbe` without the fix | Refused at request 2 with the F13 message: the cause, confirmed with caching off | 0.0094 |
| `RealThinkingBindingProbe` with the fix | Passed: 检索附件 joined, thinking was carried, and the run answered | 0.0610 |
| `RealCacheRunProbe` with the fix | Requests 1 to 3 completed. Read from / written to the cache: 0 / 1,291, then 1,291 / 2,308, then 3,599 / 2,305. Request 4 was cut at the probe's 1,024 output tokens. The closing request (tools with none to call) was cut there again, so the run failed with OutputLimit. The 6-minute part did not run. | 0.1618 |
| **Total** | | **0.2882** of the 0.30 cap |

The second run of the first draft was spent only to read the result that the first run's output had hidden. That was a
waste, and it is counted above.

## The full suite

`MSBUILDDISABLENODEREUSE=1 MINDWEAVE_TEST_SHARDS=2 MINDWEAVE_BUILD_CPUS=4 scripts/test.sh full` at `b4fdcf7` passed:
Core 976, Architecture 49, Infrastructure 2,108 passed with 75 skipped (the real-service tests), Desktop in 2 shards with
0 failed, and the 32 script tests. The run before `b4fdcf7` had the two rule-test failures described above, plus one in
`StoredNamesTests`.

## For the owner

- **F13 is fixed and confirmed against the real service.** The run that was refused now answers.
- **RealCacheRunProbe needs one more run** to check the cache points along a whole run and the 5-minute expiry. That is
  items cache-0.6.47-1 and -2 of the real plan. Its closing answer did not fit in 1,024 output tokens: adaptive thinking
  counts against that limit. The limit is now 4,096. This is not run yet, because the cap is spent. Expect about 0.15 to
  0.20 USD, with the 6-minute wait.
- **What happened to the cache in that run.** Each step read what the step before had written. Caching itself showed
  no defect.
- **Not verified.**
  - The withdrawn-tool and shortened-result cases were checked only offline.
  - The Responses adapter's reasoning items, and DeepSeek's or Kimi's `reasoning_content`, are not known to be bound to
    a conversation. Nothing changed there. The Chat Completions adapter does not send OpenRouter's signed
    `reasoning_details` back, so it does not meet this check.
