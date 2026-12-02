# P3: Keys stay safe and go only where the user chose

Five findings, by harm. Nothing was built or run for this review: every path is read from the code at `health-0.7-audited`, and the behaviour of the MCP SDK and of .NET's proxy from the installed assemblies, decompiled. A second pass re-read every cited path and line of the first four, found no guard that closes any of them, and raised the fifth from a loose end to a finding once the .NET side was confirmed. A saved model key held up for every service that is not on this machine: no path was found that sends it to a host other than the one it was saved for. P3-5 is the one case for a server on this machine.

## P3-1: A third-party server's secret reaches the model through a failed start

**What the user does.** Adds an MCP server as a local command with a secret in its environment (a token, or a database address with a password) and turns on one of its tools. Later asks a question. The model calls the tool, so the server is started. It cannot start (the token is rejected, the database is down), prints the reason to standard error and exits. Servers often print what they were given when they do this: the connection string in a connection error, the token in an "invalid token" line.

**What goes wrong.** The secret is sent to the model's service as the tool's result. It is stored in the answer and travels in a manual backup. A share does not carry it: a share keeps an answer's text and counts, no tool result. In Settings it shows in the server's error and goes onto the clipboard with "Copy details". The requirements say these values "do not appear in logs, step details or exports" (§10.4.6, adding a server, item 1). The design says standard error is used only after this server's known secrets are removed (mcp.md, decision M13). That holds for the lines that go to the log and to the list in Settings. The same lines also arrive inside the start error, and that path is not scrubbed with them.

**The path.**

- The MCP SDK puts the last lines of standard error into the exception of a process that exited: `MCP server process exited unexpectedly (exit code: N)`, then `Server's stderr tail:` and up to ten lines as the process wrote them. Both of its exit paths carry this text: a failed write throws it, and a read that ends fails the pending `initialize` with a `ClientTransportClosedException` that takes its message. Read in the installed `ModelContextProtocol.Core.dll` 2.3.1, decompiled (`StdioClientSessionTransport.GetUnexpectedExitExceptionAsync`, `ClientTransportClosedException`, `McpClient.CreateAsync`). Not run.
- `SdkMcpConnector.ConnectAsync` copies `ex.Message` into the `McpServerException` text (`src/Mindweave.Infrastructure/Tools/Mcp/SdkMcpConnector.cs:203-225`).
- `McpServerManager.StartCoreAsync` holds the server's secrets in `known` (`src/Mindweave.Application/Tools/Mcp/McpServerManager.cs:323`) but uses them only in `OnStandardError` (line 468). For the error it keeps `Scrub(message)`, which removes key shapes only (line 379), and it throws the exception with its text unchanged (line 390).
- After five failed starts the server is halted, and every later call is refused with the kept error (lines 278, 430). That copy lost key shapes only, so the lines go to the model again with each call.
- `McpTool.PrepareAsync` and `ExecuteAsync` wrap `ex.Message` in a `ToolFailureException` (`src/Mindweave.Application/Tools/Mcp/McpTool.cs:203-206`, `225-228`).
- `AnswerRunner` takes the text as it is (`src/Mindweave.Application/Conversations/AnswerRunner.Run.cs:704`, `804`), sends `"Failed: " + failure` to the model as the tool's result (line 895), and stores it in the answer's block and in the step's error detail (lines 896, 907). Nothing under `Conversations`, `Runs` or `Tools` calls `Redaction` except the manager.
- `ManualBackupDocument` takes an answer's blocks whole (`src/Mindweave.Application/ManualBackup/ManualBackupDocument.cs:122`).
- An address server has the same gap. The SDK's HTTP error carries the response body (`Response status code does not indicate success: … Response body: …`), and `HttpProblem` passes `ex.Message` on for every status but 401 and 403 (`SdkMcpConnector.cs:236-238`). An error page that lists the request headers puts the header's value on this path.
- Tests: `McpRunFlowTests.Secrets_of_a_server_stay_in_the_credential_store_and_out_of_the_log_lines` checks the lines in Settings only. `A_server_that_cannot_start_fails_the_step_with_the_reason_and_the_answer_goes_on` checks the step's text for the handshake wording, not for what else is in it. To reproduce: the fake server with `--stderr-secret --exit-at-start` and `SECRET_TOKEN` set, one tool turned on, one question; look for the token in the request the fake model receives and in the answer's `ToolResultBlock`.

**How bad.** A secret the user gave to one server goes to another company, the model's service, with no action of the user, and stays in the conversation. It needs a server that prints its secret when it fails; that is common for connection strings and rejected tokens. A tool's own result is not scrubbed of the server's secrets either, but that is the server's doing; here the app repeats text it already knows how to clean.

**Reproduced and read.** Reproduced by a failing test: [repro/P3-1.md](repro/P3-1.md). The session read the path against the code at `health-0.7-audited` and it holds: `SdkMcpConnector.cs:203-225` copies `ex.Message` into the start error; `McpServerManager.cs:323` holds the secrets as `known` and uses them only in `OnStandardError` (`:466-469`), while the thrown error is rethrown unchanged (`:390`); `McpTool.cs:203-206` and `AnswerRunner.Run.cs:704`, `:895-907` pass it to the model and store it.

## P3-2: Starting the app on another data folder deletes the keys of the main one

**What the user does.** Starts a build with `MINDWEAVE_DATA_DIR` set to another folder. The run guide gives this as the way to try a build (`docs/design/run-guide.md:24-28`, a Release build on `/tmp/mw-try`), AGENTS.md rule 4 requires it for every run from a task worktree, and this batch's own mechanical check did it ("the program started with a data folder of its own"). No button is pressed.

**What goes wrong.** A few moments after that start, every key of the channel that the other folder's database does not name is deleted from the system's key store. For a fresh folder that is all of them: every model key, the web search key and every MCP server's secrets of the main data. Back in the main data, each connection says its saved key is missing, and each MCP server with secrets must be removed and added again. The two can run at the same time, because the single-instance lock is per folder (`AppPaths.LockPath`, `InstanceKey`): the main window then loses its keys while it is open, and its next question fails.

**The path.**

- The key store is named by the channel only: `CredentialStores.ForPlatform(paths.Channel, …)` (`src/Mindweave.Infrastructure/InfrastructureServices.cs:81`, `src/Mindweave.Infrastructure/Credentials/CredentialStores.cs:22`). The data folder comes from the variable (`src/Mindweave.Infrastructure/Hosting/AppPaths.cs:48-52`). A reference carries no mark of the folder that made it (`ModelSettingsService.cs:314`, `WebSearchSettings.cs:122`, `McpServerSettings.cs:185`).
- Every successful open ends in `keys.SweepSoon()` (`src/Mindweave.Application/Startup/StartupCoordinator.cs:138`), before the first-workspace check, so a brand-new database sweeps too.
- `KeySweep.SweepAsync` lists the whole channel and keeps only what this database refers to (`src/Mindweave.Application/Credentials/KeySweep.cs:72-80`, `141-154`). Anything written more than two seconds ago and not referred to here is deleted.
- The same happens without the variable when the database file is missing at start (moved or deleted by hand): a new one is created (`src/Mindweave.Infrastructure/Sqlite/SqliteDatabase.cs:446-455`) and its sweep finds nothing referred to. Putting the file back does not bring the keys back.
- The design names one cost of the sweep, a key entered after a backup that is later restored (`docs/design/diagnostics-and-upkeep.md`, §2.3, "Keys left behind"). It does not speak of a second folder on the channel.
- The rule behind all of it: the sweep takes what this build reads from this database as every user of the channel's items. A key store named per data folder closes the cases above. It does not close a partial read: a stored `mcp.servers` value this build cannot parse reads as no servers (`src/Mindweave.Application/Tools/Mcp/McpServerSettings.cs:388-391`), and their secrets would be swept. No trigger for that exists today; it needs an older build opened on newer settings of the same schema, as after `scripts/daily.sh rollback`.
- What is known already: the 2026-11-12 batch said keys are per channel and not per data folder (gap-schema-upgrade-path-and-settings-state-2, second case) and recommended "never delete a reference the current database did not create". Its verifier added that a fresh empty folder "is not affected". That was true then; the sweep of 0.6.48 made the fresh folder the worst case. STATUS.md tracks two buttons in a daily trial (Remove all keys, 清除全部数据), not the start itself. A trial made by `scripts/daily.sh trial` is a copy and names the same items, so its start removes nothing more; any other second folder does.
- Tests: `KeySweepTests` always sweeps with the database that wrote the items. None opens a second database against the same store. To reproduce: one `MemoryCredentialStore` and two data folders; save a key in the first, run `StartupCoordinator.StartAsync` on the second, wait for `KeySweep.Latest`, then read the first folder's key.

**How bad.** Keys are lost, not leaked. Typing them again repairs it; an MCP server's enabled tools and risk choices go with the re-adding. Today it hits the `dev` channel on every preview from a task worktree and the `release` channel for whoever follows the run guide, and the three parallel lines of 0.7.x each run previews this way. On Windows the delete always succeeds. On macOS it succeeds when the same build runs on both folders; the keychain can refuse an item another build wrote, as `KeySweepTests` notes.

**Reproduced and read.** Reproduced by a failing test: [repro/P3-2.md](repro/P3-2.md). Run again on 2026-12-02, output quoted. The session read the path against the code at `health-0.7-audited` and it holds: The store is named by the channel only (`CredentialStores.cs:22`, `InfrastructureServices.cs:81`), the folder comes from the variable (`AppPaths.cs:48-52`), every ready open calls `keys.SweepSoon()` (`StartupCoordinator.cs:138`), and the sweep deletes what this database does not name (`KeySweep.cs:72-80`).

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

**Reproduced and read.** Reproduced by a failing test: [repro/P3-3.md](repro/P3-3.md). The session read the path against the code at `health-0.7-audited` and it holds: `McpServerSettings.cs:136` accepts any `http` or `https` address; `ModelSettingsService.cs:607-610` refuses `http` off this machine; `SdkMcpConnector.cs:149-153` sends the header on every request.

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

**Reproduced and read.** Reproduced by a failing test: [repro/P3-4.md](repro/P3-4.md). The session read the path against the code at `health-0.7-audited` and it holds: `KeyRemovalService` takes only the models, web search and the sweep (`KeyRemovalService.cs:21`, `:28-53`); `McpServerManager.cs:265-268` returns an open connection without reading the secrets again; only a new start meets their absence (`McpServerSettings.cs:259-263`).

## P3-5: A proxy variable sends a local model server's key and questions to the proxy in plain http

**What the user does.** Runs a model server on this machine that takes a key (a local gateway, or a server started with a key) and saves it as `http://localhost:…` with that key. Starts Mindweave where `http_proxy`, `HTTP_PROXY` or `ALL_PROXY` is set and `no_proxy` does not hold the host exactly as it stands in the address. On macOS that is a start from a terminal (`dotnet run`, `scripts/daily.sh run`); on Windows a variable set for the user reaches every program. Asks a question, tests the connection or fetches the model list.

**What goes wrong.** The request goes to the proxy, not straight to the server. It is plain http, so an http proxy receives the key in the header and the conversation in the body. A proxy on another machine gets both over the network. The form allowed plain http for this address so that "the key is never sent in plain text" (`src/Mindweave.Desktop/Text/UiText.Settings.cs:204-206`), and Settings says "Answers from a model on this computer stay on this computer" (`src/Mindweave.Desktop/Text/UiText.Connections.cs:109`; requirements §10.11.2, item 5). A local server without a key, which is the ready entry, breaks the second sentence only.

**The path.**

- `NormalizeBaseUrl` allows plain http when the host is this machine (`src/Mindweave.Application/Models/ModelSettingsService.cs:607-610`), and a typed key is saved for it like any other (lines 312-318).
- The three chat adapters share one HTTP client, built on `ChatCompletionsClient.CreateHandler()` (`src/Mindweave.Infrastructure/InfrastructureServices.cs:87`, `src/Mindweave.Infrastructure/Ai/ChatCompletionsClient.cs:32-38`). The handler sets no proxy rule, so every address uses the default proxy. The page fetcher's comment says the same: model requests use `HTTP(S)_PROXY` and `NO_PROXY` when set (`src/Mindweave.Infrastructure/Tools/GuardedPageFetcher.cs:93`).
- In .NET the default proxy comes from the variables first (`SystemProxyInfo.ConstructSystemProxy`, `HttpEnvironmentProxy.TryCreate`). `HttpEnvironmentProxy.IsBypassed` makes no exception for this machine: only a host named in `no_proxy`, exactly or by suffix, goes direct. `no_proxy=localhost` does not cover `127.0.0.1`. Read in the installed `System.Net.Http.dll` 10.0.13 of this Mac, decompiled; the Windows build of that file was not read. Not run.
- A plain http request is handed to an http proxy whole; there is no tunnel as there is for https.
- The model list and the local model's details go through the same client (`ChatCompletionsClient.cs:197-198`, `216-240`).
- The MCP transport has the rule that is missing here: `UseProxy = !IsLoopback(url)` (`src/Mindweave.Infrastructure/Tools/Mcp/SdkMcpConnector.cs:159`; decision M14, "loopback addresses connect directly").
- Without the variables the system's proxy settings decide. That was not checked on either system.
- Tests: none sets a proxy for a model request. To reproduce: a listening socket as the proxy, the test process started with `http_proxy` pointing at it, a connection `http://localhost:1/v1` with a key, then a connection test: the socket receives `POST http://localhost:1/v1/chat/completions` with the `Authorization` header.

**How bad.** For the key it is narrow: a local server with a key, a proxy variable, and no matching `no_proxy`. When all three hold, the key and every question cross to the proxy host in plain text for as long as the setup stays, and nothing on screen says so. A proxy on this machine keeps it on the machine. The wider case, a local model without a key, sends content only. That is the promise of P2; its review did not look at proxies, so it is written down here.

**Reproduced and read.** Reproduced by a failing test: [repro/P3-5.md](repro/P3-5.md). The session read the path against the code at `health-0.7-audited` and it holds: The three adapters share one handler (`InfrastructureServices.cs:87`) that sets no proxy rule (`ChatCompletionsClient.cs:32-38`); the MCP transport has the rule that is missing, `UseProxy = !IsLoopback(url)` (`SdkMcpConnector.cs:159`).

## Found sound

- **A saved model key goes only to its service** (for a server on this machine behind a proxy variable, see P3-5). The address and the key reference are one row of `service_connection`. Saving, testing, listing models and describing a local model all gate the saved key on `ServiceAddress.SameService` (scheme, host, port). Every request is built from the same frozen snapshot its key is read for (`GenerationRequests.ReadKeyAsync`, `BackgroundOfAsync`). `ServiceAddressTests` and `ModelSettingsTests` cover the gate.
- **The settings form.** A typed key does not follow to another connection: `ShowAsync` clears it, a preset for another host clears it, and a reload needs an empty key field. Typed input carried over a language switch stays in memory.
- **Transport.** No client follows redirects (the three chat adapters, Tavily, the MCP address transport), none overrides certificate checks, and a model service on plain http is refused unless it is this machine. The web search key goes to one fixed https address.
- **The key store.** No plain-text fallback; an unsupported platform refuses; listing asks for names and dates only; every call is limited to 30 seconds. Items stay on this machine: Windows items are saved as local, macOS items are not marked for sync. The interop was read against the system headers and matches.
- **Text that leaves the request path.** Errors of model services and of Tavily are scrubbed with the exact key before they are cut. The file log is scrubbed with every key the process has read or written. The diagnostic package is built from allowed fields and scrubs the logs again.
- **What leaves the machine.** Shares, manual backups and the diagnostic package hold no key, reference, service address or setting; imports write no settings table, and the task row an imported answer gets has an empty address and an empty reference. No key or relay address is in the source, and the tracked files hold no key-shaped string.
- **The sweep's own logic.** Its list of referrers is complete (connections, web search, MCP servers, unfinished tasks), and the stored names it reads have not changed since they were first written. A save racing the sweep would need more than two seconds between writing the item and storing its reference.
- **An MCP local command** gets only the basic environment and the user's variables; the app's own environment is not passed on.
- **Accepted in the design, so not reported:** restoring an older backup removes keys entered later (D2 §2.3), also when the user then goes back to the replaced database; MCP arguments are stored and shown in plain, and the form says so.
- **A loose end that does not threaten this promise.** A key of the model for background work can be replaced or removed while an accepted answer still needs it (`GenerationCoordinator.Uses` and `CredentialRefsInUseAsync` look at the task's own model only); that answer then fails with a readable reason.

## Not looked at

- The real key stores. Nothing was run on macOS or Windows: how the keychain treats another build of the app (prompts, refused deletes), and Credential Manager.
- The Windows limit of 2,560 bytes for one item against an MCP server's secrets, which are one JSON item. The 2026-11-12 row gap-native-interop-4 was closed as "keys far below"; that no longer holds for MCP. It fails closed with "Couldn't save", so it is not a finding here.
- The views: whether key fields are masked on screen.
- The MCP SDK beyond the points cited. Its sign-in paths are not used.
- An MCP address with a key inside it is stored and shown in plain, like arguments, but the form's note names arguments only. No path out of the machine was found for it.
- The rest of `Application/Preferences` (appearance, sidebar, layout, onboarding, personal note): searched and skimmed, no keys there.
- The page fetcher and its address guard, and `scripts/real-api.sh`, beyond a first look.
