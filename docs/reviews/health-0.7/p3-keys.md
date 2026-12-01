# P3: Keys stay safe and go only where the user chose

Four findings, by harm. Nothing was built or run for this review: every path is read from the code at `health-0.7-audited`, and the MCP SDK's behaviour from its source and from the strings of the installed package. The model key itself held up: no path was found that sends a saved model key to a host other than the one it was saved for.

## P3-1: A third-party server's secret reaches the model through a failed start

**What the user does.** Adds an MCP server as a local command with a secret in its environment (a token, or a database address with a password) and turns on one of its tools. Later asks a question. The model calls the tool, so the server is started. It cannot start (the token is rejected, the database is down), prints the reason to standard error and exits. Servers often print what they were given when they do this: the connection string in a connection error, the token in an "invalid token" line.

**What goes wrong.** The secret is sent to the model's service as the tool's result. It is stored in the answer and travels in a manual backup. In Settings it shows in the server's error and goes onto the clipboard with "Copy details". The design says standard error is used only after this server's known secrets are removed (mcp.md, decision M13). That holds for the lines that go to the log and to the list in Settings. The same lines also arrive inside the start error, and that path is not scrubbed with them.

**The path.**

- The MCP SDK puts the last lines of standard error into the exception of a process that exited: `MCP server process exited unexpectedly (exit code: N)`, then `Server's stderr tail:` and the lines. Both of its exit paths carry this text: a failed write throws it, and a read that ends fails the pending `initialize` with a `ClientTransportClosedException` that takes its message. Read in the SDK's source on its main branch; the strings are in the installed `ModelContextProtocol.Core.dll` 2.3.1. Not run.
- `SdkMcpConnector.ConnectAsync` copies `ex.Message` into the `McpServerException` text (`src/Mindweave.Infrastructure/Tools/Mcp/SdkMcpConnector.cs:203-225`).
- `McpServerManager.StartCoreAsync` holds the server's secrets in `known` (`src/Mindweave.Application/Tools/Mcp/McpServerManager.cs:323`) but uses them only in `OnStandardError` (line 468). For the error it keeps `Scrub(message)`, which removes key shapes only (line 379), and it throws the exception with its text unchanged (line 390).
- `McpTool.PrepareAsync` and `ExecuteAsync` wrap `ex.Message` in a `ToolFailureException` (`src/Mindweave.Application/Tools/Mcp/McpTool.cs:203-206`, `225-228`).
- `AnswerRunner` takes the text as it is (`src/Mindweave.Application/Conversations/AnswerRunner.Run.cs:704`, `804`), sends `"Failed: " + failure` to the model as the tool's result (line 895), and stores it in the answer's block and in the step's error detail (lines 896, 907). Nothing under `Conversations`, `Runs` or `Tools` calls `Redaction` except the manager.
- `ManualBackupDocument` takes an answer's blocks whole (`src/Mindweave.Application/ManualBackup/ManualBackupDocument.cs:122`).
- An address server has the same gap. The SDK's HTTP error carries the response body (`Response status code does not indicate success: … Response body: …`), and `HttpProblem` passes `ex.Message` on for every status but 401 and 403 (`SdkMcpConnector.cs:236-238`). An error page that lists the request headers puts the header's value on this path.
- Tests: `McpRunFlowTests.Secrets_of_a_server_stay_in_the_credential_store_and_out_of_the_log_lines` checks the lines in Settings only. `A_server_that_cannot_start_fails_the_step_with_the_reason_and_the_answer_goes_on` checks the step's text for the handshake wording, not for what else is in it. To reproduce: the fake server with `--stderr-secret --exit-at-start` and `SECRET_TOKEN` set, one tool turned on, one question; look for the token in the request the fake model receives and in the answer's `ToolResultBlock`.

**How bad.** A secret the user gave to one server goes to another company, the model's service, with no action of the user, and stays in the conversation. It needs a server that prints its secret when it fails; that is common for connection strings and rejected tokens. A tool's own result is not scrubbed of the server's secrets either, but that is the server's doing; here the app repeats text it already knows how to clean.

## P3-2: Starting the app on another data folder deletes the keys of the main one

**What the user does.** Starts a build with `MINDWEAVE_DATA_DIR` set to another folder. The run guide gives this as the way to try a build (`docs/design/run-guide.md:24-28`, a Release build on `/tmp/mw-try`), AGENTS.md rule 4 requires it for every run from a task worktree, and this batch's own mechanical check did it ("the program started with a data folder of its own"). No button is pressed.

**What goes wrong.** A few moments after that start, every key of the channel that the other folder's database does not name is deleted from the system's key store. For a fresh folder that is all of them: every model key, the web search key and every MCP server's secrets of the main data. Back in the main data, each connection says its saved key is missing, and each MCP server with secrets must be removed and added again. The two can run at the same time, because the single-instance lock is per folder (`AppPaths.LockPath`, `InstanceKey`): the main window then loses its keys while it is open, and its next question fails.

**The path.**

- The key store is named by the channel only: `CredentialStores.ForPlatform(paths.Channel, …)` (`src/Mindweave.Infrastructure/InfrastructureServices.cs:81`, `src/Mindweave.Infrastructure/Credentials/CredentialStores.cs:22`). The data folder comes from the variable (`src/Mindweave.Infrastructure/Hosting/AppPaths.cs:48-52`). A reference carries no mark of the folder that made it (`ModelSettingsService.cs:314`, `WebSearchSettings.cs:122`, `McpServerSettings.cs:185`).
- Every successful open ends in `keys.SweepSoon()` (`src/Mindweave.Application/Startup/StartupCoordinator.cs:138`), before the first-workspace check, so a brand-new database sweeps too.
- `KeySweep.SweepAsync` lists the whole channel and keeps only what this database refers to (`src/Mindweave.Application/Credentials/KeySweep.cs:72-80`, `141-154`). Anything written more than two seconds ago and not referred to here is deleted.
- The same happens without the variable when the database file is missing at start (moved or deleted by hand): a new one is created (`src/Mindweave.Infrastructure/Sqlite/SqliteDatabase.cs:446-455`) and its sweep finds nothing referred to. Putting the file back does not bring the keys back.
- What is known already: the 2026-11-12 batch said keys are per channel and not per data folder (gap-schema-upgrade-path-and-settings-state-2, second case) and recommended "never delete a reference the current database did not create". Its verifier added that a fresh empty folder "is not affected". That was true then; the sweep of 0.6.48 made the fresh folder the worst case. STATUS.md tracks two buttons in a daily trial (Remove all keys, 清除全部数据), not the start itself. A trial made by `scripts/daily.sh trial` is a copy and names the same items, so its start removes nothing more; any other second folder does.
- Tests: `KeySweepTests` always sweeps with the database that wrote the items. None opens a second database against the same store. To reproduce: one `MemoryCredentialStore` and two data folders; save a key in the first, run `StartupCoordinator.StartAsync` on the second, wait for `KeySweep.Latest`, then read the first folder's key.

**How bad.** Keys are lost, not leaked. Typing them again repairs it; an MCP server's enabled tools and risk choices go with the re-adding. Today it hits the `dev` channel on every preview from a task worktree and the `release` channel for whoever follows the run guide, and the three parallel lines of 0.7.x each run previews this way. On Windows the delete always succeeds. On macOS it succeeds when the same build runs on both folders; the keychain can refuse an item another build wrote, as `KeySweepTests` notes.

## P3-3: An MCP server's header is sent over plain http to any host, without a word

**What the user does.** Adds an MCP server by address, types `http://…` for a server that is not on this machine (a small server of their own with no certificate, or a mistyped scheme), and gives it a header such as `Authorization: Bearer …`. Confirms.

**What goes wrong.** The app accepts it and says nothing. From then on the header's value crosses the network in plain text on every request to that server. For a model connection the app refuses exactly this, with the words "Only https addresses are allowed (except addresses on this computer), so the key is never sent in plain text" (`src/Mindweave.Desktop/Text/UiText.Settings.cs:204-206`).

**The path.**

- `McpServerSettings.Preview` accepts any `http` or `https` address (`src/Mindweave.Application/Tools/Mcp/McpServerSettings.cs:136`); of the address it refuses only a user name or password. The confirmation shows the address and the header's name (`McpServersPanel.Review`), with no note.
- `ModelSettingsService.NormalizeBaseUrl` refuses `http` unless the host is this machine (`src/Mindweave.Application/Models/ModelSettingsService.cs:607-610`). The two forms protect the same kind of secret differently.
- `SdkMcpConnector.ConnectAsync` puts the value in `AdditionalHeaders` and connects (`src/Mindweave.Infrastructure/Tools/Mcp/SdkMcpConnector.cs:148-176`); the SDK adds these headers to every request. An address that is not loopback also goes through the system proxy (line 159).
- Decision M14 (mcp.md) allows "any address the user fills in", local and LAN addresses included. It settles which hosts may be reached, as against the limits on addresses the model writes. It does not speak of sending a secret without encryption.
- Tests: `McpServerTests.A_draft_that_cannot_run_is_refused_with_the_reason` refuses `ftp://`, a user name in the address and a bad header; no case has `http://` with a header.

**How bad.** The secret can be read by anyone on the path for as long as the server stays added, and the user is not told. It takes a user who types `http://`; a server on a rented machine or a home network without a certificate is where that happens. Refusing plain http outright would break servers on a home network, so the gap is the silence at the confirmation.

## P3-4: “移除所有密钥” leaves a connected MCP server running with its secrets

**What the user does.** Has an MCP server with a secret connected (it started when a tool was called, or by 启动 in Settings). Presses 移除所有密钥 in 数据与存储 and confirms. The dialog said "MCP servers with secrets must be added again", and the result says the keys were removed from this computer.

**What goes wrong.** The connected server keeps working with the removed secret until the app quits or the server is stopped. A local command still has the token in its environment; an address server still gets the header on every request. A later question calls its tools as before, side effects included.

**The path.**

- `KeyRemovalService.RemoveAllAsync` stops the requests that use a model key, clears the web search reference and deletes every item (`src/Mindweave.Application/Credentials/KeyRemovalService.cs:28-53`). It does not know the MCP connections: its constructor takes the models, web search and the sweep.
- The secrets were read once, when the server started (`McpServerManager.StartCoreAsync`, `src/Mindweave.Application/Tools/Mcp/McpServerManager.cs:315-324`), and live on in the process or the transport.
- `McpServerManager.ConnectAsync` returns the open connection without reading anything (`McpServerManager.cs:265-268`), so `CallAsync` succeeds.
- Only a new start finds the secrets gone (`McpServerSettings.ReadSecretsAsync`, `src/Mindweave.Application/Tools/Mcp/McpServerSettings.cs:259-263`).
- Removing one server stops it first (`McpServerManager.RemoveAsync`, line 155), and 清除全部数据 ends the session, so only this action is affected. A run on a model server on this machine saved without a key is not stopped either, since no model key is in use.
- Tests: `KeySweepTests.Removing_all_keys_deletes_every_item_and_stops_what_uses_the_key` adds a server but never starts it; it checks only that its secrets read as missing. To reproduce: start the fake server with a secret, call `RemoveAllAsync`, then `McpServerManager.CallAsync`: the call succeeds.

**How bad.** The user chose that no key of theirs is used any more, and one still is while the app stays open. It ends by itself at quit, and the stated use is "before deleting the app", so the window is short. The harm is that the screen says something that is not yet true.

## Found sound

- **A saved model key goes only to its service.** The address and the key reference are one row of `service_connection`. Saving, testing, listing models and describing a local model all gate the saved key on `ServiceAddress.SameService` (scheme, host, port). Every request is built from the same frozen snapshot its key is read for (`GenerationRequests.ReadKeyAsync`, `BackgroundOfAsync`). `ServiceAddressTests` and `ModelSettingsTests` cover the gate.
- **The settings form.** A typed key does not follow to another connection: `ShowAsync` clears it, a preset for another host clears it, and a reload needs an empty key field. Typed input carried over a language switch stays in memory.
- **Transport.** No client follows redirects (the three chat adapters, Tavily, the MCP address transport), none overrides certificate checks, and a model service on plain http is refused unless it is this machine. The web search key goes to one fixed https address.
- **The key store.** No plain-text fallback; an unsupported platform refuses; listing asks for names and dates only; every call is limited to 30 seconds. The interop was read against the system headers and matches.
- **Text that leaves the request path.** Errors of model services and of Tavily are scrubbed with the exact key before they are cut. The file log is scrubbed with every key the process has read or written. The diagnostic package is built from allowed fields and scrubs the logs again.
- **What leaves the machine.** Shares, manual backups and the diagnostic package hold no key, reference, service address or setting; imports write no settings table. No key or relay address is in the source, and the tracked files hold no key-shaped string.
- **The sweep's own logic.** Its list of referrers is complete (connections, web search, MCP servers, unfinished tasks), and the stored names it reads have not changed since they were first written. A save racing the sweep would need more than two seconds between writing the item and storing its reference.
- **An MCP local command** gets only the basic environment and the user's variables; the app's own environment is not passed on.
- **Accepted in the design, so not reported:** restoring an older backup removes keys entered later (D2 §2.3), also when the user then goes back to the replaced database; MCP arguments are stored and shown in plain, and the form says so.
- **Two loose ends that do not threaten this promise.** The chat handler uses the default proxy for a server on this machine too (the MCP transport does not), so with an `http_proxy` variable and no `no_proxy` a local server's requests go to that proxy. A key of the model for background work can be replaced or removed while an accepted answer still needs it (`GenerationCoordinator.Uses` and `CredentialRefsInUseAsync` look at the task's own model only); that answer then fails with a readable reason.

## Not looked at

- The real key stores. Nothing was run on macOS or Windows: how the keychain treats another build of the app (prompts, refused deletes), and Credential Manager.
- The Windows limit of 2,560 bytes for one item against an MCP server's secrets, which are one JSON item. The 2026-11-12 row gap-native-interop-4 was closed as "keys far below"; that no longer holds for MCP. It fails closed with "Couldn't save", so it is not a finding here.
- The views: whether key fields are masked on screen.
- The MCP SDK beyond the points cited. Its sign-in paths are not used.
- An MCP address with a key inside it is stored and shown in plain, like arguments, but the form's note names arguments only. No path out of the machine was found for it.
- The rest of `Application/Preferences` (appearance, sidebar, layout, onboarding, personal note): searched and skimmed, no keys there.
- The page fetcher and its address guard, and `scripts/real-api.sh`, beyond a first look.
