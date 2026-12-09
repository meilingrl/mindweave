# Local model servers: results, 2026-12-10

Items of the unverified sweep ([items.md](items.md) on `task/unverified-sweep`) checked against a real model server on
this Mac, the way the product talks to it: the product's own adapters and services, no key, an address on this machine.
The checks are the opt-in tests `RealLocalServerTests` (added on this branch) and `RealResponsesTests`, category `RealApi`.
Console output of each run is in `local-output/<id>.txt`.

| Id | Server and model | Check | Result (passed / failed / mixed) | What was seen | Output file |
| --- | --- | --- | --- | --- | --- |
| connections-0.6.42-2 | Ollama 0.40.21, qwen3:4b (Q4_K_M, 2.5 GB) | `RealLocalServerTests.A_connection_to_the_local_server_lists_describes_and_answers_with_a_tool_step`: list the server's models and describe one with no key, save the connection with what the server said, ask a question that needs a tool, through the product's services and `ProtocolChatClient` | passed | Listed `qwen3:4b`; described as tools yes, images no, reasoning yes, context 4,096 (the server names no `num_ctx`, so Ollama's default; its log shows the model loaded with `n_ctx = 4096`, so the two agree). The run made 2 answer requests, called the tool once, answered `1804`; no key was sent. 45 s. | `local-output/connections-0.6.42-2.txt` |
| reasoning-0.8.21-2 | Ollama 0.40.21, qwen3:4b | `RealLocalServerTests.Reasoning_sent_back_with_tool_calls_is_accepted`: the product's `ChatCompletionsClient` asks for a tool, then sends the reply's reasoning back with its tool calls and the tool's result; the request bodies on the wire are read | passed | The first reply streamed 3,629 characters of reasoning in Ollama's `reasoning` field (not `reasoning_content`) and made 1 call; the product kept it with the call in field `reasoning`. The second request's assistant message carried `role, content, tool_calls, reasoning`; Ollama answered HTTP 200 and replied `1804`, complete. Whether Ollama feeds that reasoning to the model cannot be seen from outside; it accepts it. OpenRouter, the other half of the 0.8.21 line, is not a local server and was not checked. | `local-output/reasoning-0.8.21-2.txt` |
