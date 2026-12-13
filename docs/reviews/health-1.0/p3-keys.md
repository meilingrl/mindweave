# P3: Keys stay safe and go only where the user chose

Two findings, by harm. Nothing was built or run: every path is read from the code at commit 0bb7a90 (0.9.0). The five findings of the 0.7 batch (P3-1 to P3-5) were each fixed in a later version; I read every fix. Four hold. The fix of the old P3-1 covers the start error, the exit reason and a protocol error, and leaves one path open; that is P3-1 below. No path was found that sends a saved model key, the web search key or an MCP header to a host other than the one it was saved for.

## What I read

Whole files:

- `src/Mindweave.Application/Credentials/`: `KeySweep.cs`, `KeyHolders.cs`, `StoredKeys.cs`, `RetiredCredentials.cs`, `KeyRemovalService.cs`.
- `src/Mindweave.Infrastructure/Credentials/`: `CredentialStores.cs`, `MacKeychainCredentialStore.cs`, `WindowsCredentialStore.cs` (read from code; not run on Windows).
- `src/Mindweave.Application/Models/ModelSettingsService.cs`; `Conversations/GenerationRequests.cs`; `MeaningSearch/EmbeddingRequests.cs`; `Preferences/WebSearchSettings.cs`.
- `src/Mindweave.Infrastructure/Ai/`: `AiHttp.cs`, `LoopbackDirectProxy.cs`, `EmbeddingsClient.cs`, `LocalModelDetails.cs`, `ProtocolChatClient.cs`; in `ChatCompletionsClient.cs`, `MessagesClient.cs` and `ResponsesClient.cs` the handler, every place the key or the address is used, and the model list.
- MCP: `McpServerSettings.cs`, `McpServerManager.cs`, `McpTool.cs`, `McpServerConfig.cs`, the launch and exception parts of `McpContracts.cs`, `Infrastructure/Tools/Mcp/SdkMcpConnector.cs`.
- `Application/Diagnostics/`: `Redaction.cs`, `KnownSecrets.cs`, `DiagnosticPackage.cs`; `Infrastructure/Logging/FileLoggerProvider.cs`; `Infrastructure/Tools/TavilySearchProvider.cs`; `Application/Startup/EraseAll.cs`.

In part: `ModelSettingsViewModel.cs` (the key field, presets, save, test, list), `McpServersPanel.cs` (the add form), `AnswerRunner.Run.cs` (a tool's failure and result), `GenerationCoordinator.cs` (counting and stopping by key), `MeaningIndex.cs`, `SqliteModelSettingsStore.cs`, `StartupCoordinator.cs`, `CompositionRoot.cs`, `InfrastructureServices.cs`, `AppPaths.cs`, `Directory.Build.props`.

Tests: `KeySweepTests`, `KeySweepSecondFolderTests`, `ModelKeyTests`, `McpStartErrorSecretTests`, `McpRunFlowTests` (the secret and the error-result cases), `PlatformCredentialStoreTests`, the fake MCP server's tools, and the names of the rest.

The trail led out of the list twice: into `AnswerRunner` and `ManualBackupDocument` (where a tool's text is stored and exported), and into the model settings form (how a connection's address changes).

## What I tried and found sound

- **A saved model key goes only to its service.** The address and the reference are one row. Save, test, embedding test, model list and local details all take the saved key through `KeyForAsync`, gated on scheme, host and port (`ModelSettingsService.cs:709-723`). A changed scheme or port on this computer counts as another service. A task carries its address and reference frozen together; unfinished tasks are interrupted at start, never sent again. The background model and the embedding model read their own key for their own address.
- **Request building.** The key is only ever a header (`Authorization`, or `x-api-key` for Messages and for Anthropic's model list). No adapter puts it in an address or a body. No client follows redirects. The chat and embedding clients share one handler rule; a server on this computer is reached directly whatever the proxy (old P3-5, holds, `LocalServerProxyTests`). Plain http is refused off this computer; a user name in the address is refused.
- **Failure texts.** Every adapter failure is scrubbed with the request's key before it is cut. I tried a key with a line break or a non-ASCII character: the header error names no value. The file log scrubs with every key the session read or wrote; the session's own list is the one the logger holds (`CompositionRoot.cs:42-55`).
- **The key sweep** (old P3-2, holds). It deletes only what this data folder once saw referred to and nothing refers to now. I tried: a save racing the sweep, a restored older backup, a second folder, an unreadable `mcp.servers` value (a bad address throws and the sweep stops; nothing is deleted), an unreadable seen list (nothing is deleted).
- **Remove all keys and erase** (old P3-4, holds). A server with secrets is stopped before its item goes; a start under way when it is stopped closes its own connection (`McpServerManager.cs:356-362`, `:400-403`).
- **MCP start errors, exit reasons, protocol errors and standard error** (old P3-1, this part holds) are scrubbed with the server's values before they are kept, logged or thrown. A local command gets the basic environment and the user's variables only. The header warning for plain http off this computer is in place (old P3-3).
- **Channel isolation.** The key store's name is `Mindweave.<channel>` from the build property; no environment variable changes it. macOS matches the service name exactly; Windows filters on the prefix with its slash, so one channel's name cannot be the start of another's (read from code). Tests that touch the real store use throw-away names; every test host registers a store of its own.
- **Web search.** One fixed https address, no redirects, failures scrubbed with the key.
- **No deep link, command-line argument or imported file** writes a connection, a key reference or a server.

## P3-1: A tool's result carries its server's secret to the model and into stored data

**What the user does.** Adds an MCP server as a local command with a secret in its environment (a token, or a database address with a password), or as an address with a header, and turns on a tool. Asks a question. The model calls the tool, and the call fails at the server: the database is down, the token is rejected. The server answers with a result marked as an error whose text names what it was given (the connection string in a connection error, the token in an "invalid token" line). The MCP protocol tells servers to report a failed call this way. A successful result that holds the value (a tool that lists its environment) takes the same path.

**What goes wrong.** The secret goes to the model's service as the tool's result. It is stored in the answer's block and in the step's error detail, and a manual backup carries it. The requirements say these values "do not appear in logs, step details or exports" (§10.4.6, item 1). The app knows the values and removes them from every other text of this server; this path has no scrub at all, not even of key shapes.

**The path.**

- `SdkMcpConnector.Connection.CallToolAsync` returns the content as the server sent it (`src/Mindweave.Infrastructure/Tools/Mcp/SdkMcpConnector.cs:327`, `:367-375`). Only an exception goes through `_scrub` (`:334-341`).
- `McpServerManager.CallAsync` returns the result unchanged (`src/Mindweave.Application/Tools/Mcp/McpServerManager.cs:185-198`). The server's secrets are held only inside `StartCoreAsync` and `WatchAsync` (`:319`, `:337`, `:414`).
- `McpTool.ExecuteAsync` renders the text. For an error result it throws `ToolFailureException` with up to 2,000 characters of it (`src/Mindweave.Application/Tools/Mcp/McpTool.cs:234-238`); otherwise it returns it as the output (`:243`).
- `AnswerRunner` takes the failure text as it is (`src/Mindweave.Application/Conversations/AnswerRunner.Run.cs:758-761`), sends "Failed: " plus the text to the model (`:851`), and stores it in the `ToolResultBlock` (`:852`) and in the step's `ErrorDetail` (`:863`). A successful result is stored as a resource (`:802`) and sent (`:819-840`).
- `ManualBackupDocument` takes an answer's blocks whole and the resource a tool result names (`src/Mindweave.Application/ManualBackup/ManualBackupDocument.cs:122`, `:189-194`).
- Nothing under `Application/Conversations` or `Application/Tools` calls `Redaction` except the MCP manager and settings.
- The doc comment of `McpServerSecrets.Scrub` states the rule this breaks: "Every text that comes from the server or from the library about it goes through this" (`src/Mindweave.Application/Tools/Mcp/McpServerSettings.cs:20-24`).
- Tests: `McpStartErrorSecretTests` covers a server that cannot start. `McpRunFlowTests.An_error_result_goes_back_as_an_error_marked_untrusted` uses the fake server's `fail` tool, whose text is "数据库连接失败" with no secret in it. The fake server's `env` tool lists the environment; no test calls it with a secret set. To try: the fake server with `SECRET_TOKEN` set, the `env` tool turned on, one question; look for the token in the request the fake model receives and in the stored block.

**How bad.** A secret the user gave to one server goes to another company, the model's service, and stays in the conversation and in its backups. It needs a server that names its secret in a result; for a rejected token or an unreachable database that is common. The 0.7 batch saw this path and left it as "the server's doing". It is the same leak as the old P3-1 by the path a failed call normally takes, and the fix in 0.6.56 ("a failed call’s text", changes.md) closed only the protocol-error form of it. A value shorter than 8 characters is not scrubbed anywhere, by design.

## P3-2: A key replaced or dropped in the session it was saved in stays in the key store for good

**What the user does.** Saves a connection to a hosted service with a key. Later in the same run of the app, opens that connection, picks the Ollama preset (or types an address on this computer), leaves the key field empty and saves. The connection now points at the local server and needs no key.

**What goes wrong.** The key of the hosted service stays in Keychain or Credential Manager. Nothing refers to it, nothing in the app shows it, and no later start removes it. Only "Remove all keys" or erasing all data takes it away; deleting the app leaves it.

**The path.**

- `ModelSettingsService.SaveAsync` drops the reference when the address is another service (`src/Mindweave.Application/Models/ModelSettingsService.cs:352`). `replaced` is set only when a new key is typed (`:355-361`). A local address is saved with an empty reference (`:364-369`), and nothing is retired or deleted (`:404-407`).
- The sweep deletes only what an earlier sweep of this folder saw referred to (`src/Mindweave.Application/Credentials/KeySweep.cs:86-89`). It records what is referred to at the moment it runs (`:97-98`). A sweep runs once, at start. An item written and dropped between two starts is never recorded, so no sweep ever deletes it. The remark in the file says so and relies on the holders: "the holders delete what they replace" (`:16`). This holder does not.
- Two more ways to the same end, each needing a key store that fails at that moment: web search's Remove key clears the reference first and swallows a failed delete (`src/Mindweave.Application/Preferences/WebSearchSettings.cs:130-136`, `:208-222`); removing an MCP server does the same (`src/Mindweave.Application/Tools/Mcp/McpServerSettings.cs:251-261`). A write that lands after the 30-second limit is named in the code as leaving such an item (`src/Mindweave.Infrastructure/Credentials/CredentialStores.cs:83-86`).
- When a start lies between saving the key and dropping it, the item was seen and the next start removes it. So the gap is the same-session case only.
- Tests: `KeySweepTests.Only_a_key_this_folder_referred_to_before_goes_once_nothing_refers_to_it` sweeps once while the item is referred to, then drops it. No test drops a reference that no sweep has seen. No test saves a local address over a connection that has a key.

**How bad.** Nothing leaks: the item stays in the system's key store, protected as before. The harm is that a key the user has stopped using stays on the computer without a trace in the app, against "keys left behind" of the upkeep design (§2.3). It came with the fix of the old P3-2: before it, the sweep removed every item nothing referred to.

## Not looked at

- The real key stores. Nothing was run. How the macOS keychain treats a build with another signature (prompts, refused reads or deletes) matters for people who build 1.0.0 themselves (D-066: no signed build); it cannot be read from code.
- The MCP SDK itself. In the SSE fallback the server names the address later requests go to; whether the SDK holds it to the same host was not checked. The server already has the header, so I see no harm in it for this promise.
- An MCP address with a key in its query is stored and shown in plain, like arguments; the form's note names arguments only. No path out of the computer was found for it: the log never holds the address, and no export holds settings.
- The page fetcher and its address guard: no key passes through them.
