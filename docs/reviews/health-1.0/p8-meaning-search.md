# P8: search by meaning

Audited commit: `0bb7a90` (version 0.9.0). Reading only: nothing was built or run. Every claim below is read from code, on macOS and on Windows alike (no code on this path differs by platform).

## The promise

Search by meaning matches the content the user has now, and text goes only to the embedding connection the user chose.

## What was read

Whole files:

- `src/Mindweave.Application/MeaningSearch/`: `MeaningIndex.cs`, `MeaningSearchService.cs`, `EmbeddingRequests.cs`, `PassageSearch.cs`, `Vectors.cs` (with `RankFusion`)
- `src/Mindweave.Application/Storage/IEmbeddingStore.cs`, `src/Mindweave.Application/Ai/EmbeddingContracts.cs`
- `src/Mindweave.Infrastructure/Sqlite/SqliteEmbeddingStore.cs`, `SqlitePassageStore.cs`, migration v28 to v32 in `Migrations/SchemaMigrations.cs`
- `src/Mindweave.Infrastructure/Ai/EmbeddingsClient.cs`, the client's registration in `InfrastructureServices.cs`
- `src/Mindweave.Application/Tools/SearchConversationsTool.cs`, and the search paths of `SearchSummariesTool.cs` and `SearchAttachmentsTool.cs`
- `src/Mindweave.Desktop/ViewModels/Pages/NetworkSearch.cs`, the embedding choice in `ModelConnectionsViewModel.cs`, `Text/UiText.MeaningSearch.cs`
- the tests: `tests/Mindweave.Infrastructure.Tests/MeaningSearch/` (four files), `tests/Mindweave.Desktop.Tests/MeaningSearchUiTests.cs`, `tests/Mindweave.Testing/FakeEmbeddingClient.cs`; the names and the relevant bodies of `PassageSearchUiTests.cs`

In part, where a trail led out: `ModelSettingsService.cs` (roles, snapshots, `SaveAsync`, `RemoveConnectionAsync`), `GenerationRequests.ReadKeyAsync`, `GenerationCoordinator.RunInSlotAsync`, `SqliteConversationStore.cs` (how blocks and states are written), `SqliteResourceStore.cs` (chunks, abandoned resources), `SqliteArchiveStore.cs`, `Application/Runs/RunServices.cs` (stored tool results), `Application/Resources/ResourceService.cs` (draft attachments), `AppHost.EndAsync`, `AppStartup`, `Core/Resources/ResourceChunker.cs`, requirements §10.11.3, architecture §18.4, `docs/design/ask-anywhere.md` §7.

## Tried and found sound

- **Vectors go with their content.** Every owner column of `embedding` cascades (v28), a conversation's delete is a real delete, and a test holds it for messages and resources. Erase and restore swap or empty the whole database, so no vector can outlive its content there. The index is stopped before the database closes (`AppHost.cs:316`).
- **Indexed text does not change under its vector.** A message is indexed only in a final state (`SqlitePassageStore.Searchable`), and its blocks are written with that state; a retry is a new message. A summary edit is a new version, and only current versions are searched, even before the next pass deletes the old vectors (`SqliteEmbeddingStore.cs:237`). A resource's chunks are written once and never replaced. No statement moves a conversation or resource to another workspace, so `embedding.workspace_id` cannot go stale.
- **No endless round.** A summary body, a searchable message and a chunk's text are never empty (schema checks, `Searchable`, `SqliteResourceStore.Insert`), so every pending piece yields at least one text and a round always makes progress or stops.
- **Another model or dimension.** The identity is address plus model name; search and build both filter by it, so two models' vectors are never compared. A vector of another length or a damaged one is deleted at the next search that meets it and indexed again.
- **The client.** No redirects, a body limit, one vector per text by index, all finite and of one length; failures leave scrubbed of the key. A Messages connection is refused before anything is sent.
- **A search sends only its words**, only when something in reach has a vector, and only on Enter in the network's box. The words go to the embedding model read at that moment.
- **The tool for conversations** leaves out the conversation's own messages and its ancestors' ranges before the limit is applied, and never reads another workspace.
- **Removing the connection or its key** turns the setting off or pauses building; nothing else is chosen in its place.

Seen and not reported as findings:

- A draft attachment is indexed as soon as it is extracted, before its question is sent. The design says so ("an extracted attachment"), and the consent says "each new piece of content".
- Restoring a backup brings back the embedding setting the backup had, also when the user turned search by meaning off since. This is what a restore does to every setting.
- Messages of archived conversations are found by the user's search and by the tool. The requirements say this for summaries and are silent for messages.
- A vector is made with the conversation's title of that moment and is not made again when the title changes.

## Findings

### P8-1: Turning search by meaning off, or choosing another model, does not stop a build that is running

**What the user does.** Chooses an embedding model on a remote connection. Building starts. The user changes their mind and sets "Search by meaning" to Off, or chooses a model on this computer instead.

**What goes wrong.** The pass that is running goes on sending text to the first connection until everything pending is indexed. On a large library at idle priority this can be most of the library and can take hours. Only then does the next pass read the setting, delete those vectors, and turn off or start again with the new model. Meanwhile Settings show the setting as Off (or the new model) and the index line as "Building".

**The path.** `MeaningIndex.PassAsync` reads the chosen model once (`MeaningIndex.cs:179-180`) and then loops over rounds with that snapshot until nothing is pending (`:203-245`); nothing in the loop reads the setting again. `OnSettingsChanged` (`:354-359`) only completes `_settingsSignal`, and `LoopAsync` awaits that signal only after `BuildAsync` has returned (`:322`, `:340-343`). The key is still readable, because the connection was not removed, so `EmbeddingRequests.EmbedAsync` keeps succeeding. The tests change the setting only between passes built by hand (`MeaningSearchTests.cs:328-349`).

**How bad.** Text goes to a connection the user has stopped choosing. Quitting the app is the only way to stop it.

### P8-2: The statement shown before a remote model is turned on names summaries and attachments, not conversations

**What the user does.** Chooses an embedding model on a connection that is not on this computer, reads the statement, and confirms.

**What goes wrong.** The statement says "the text of all summaries and attachments in every workspace, about N characters, is sent there once" (Chinese: “所有工作区的总结和附件的文字”). Since step 2 the index also sends every question and answer of every conversation, and the text of every stored tool result (fetched web pages, results of third-party tools). The number N counts them; the words do not name them. The hint above the setting also speaks only of "searching summaries and attachments".

**The path.** `UiText.MeaningSearch.cs:31-33` (the statement) and `:25-27` (the hint), shown by `ModelConnectionsViewModel.cs:211-231`. What is sent: `SqliteEmbeddingStore.PendingAsync` takes summaries (`:51-64`), every searchable message (`:71-96`) and every row of `resource_chunk` whatever its resource (`:103-110`); tool results are stored as resources with chunks (`RunServices.cs:47-52`). `IndexedCharactersAsync` (`:204-212`) counts all three. Requirements §10.11.3 item 2 asks for "the text of all workspaces". `MeaningSearchUiTests.cs:112` compares the statement with itself.

**How bad.** Every user who turns the setting on with a remote model agrees to less than what is sent. The conversations are the larger and more private part.

### P8-3: Moving the chosen embedding model's connection to another address sends everything there with no statement

**What the user does.** Has an embedding model on the local server chosen for search by meaning (chosen at once, no statement, as designed). Later edits that connection: a new address elsewhere and its key, for example to use a hosted server for its chat models.

**What goes wrong.** The embedding model stays chosen. The index sees a new identity, deletes the vectors, and sends the text of all workspaces to the new address. Nothing in Settings says so. If the new service does not have a model of that name, the first request, with the first ten texts, has still been sent before the refusal.

**The path.** The statement exists only where the model is chosen in the list (`ModelConnectionsViewModel.ChooseEmbeddingAsync`, `:201-234`). `ModelSettingsService.SaveAsync` writes the new address to the model and to every model of the same connection (`ModelSettingsService.cs:306`, `:375-402`) and raises `Changed` (`:409`); it does not look at the embedding role. `MeaningIndex.PassAsync` then builds the identity from the new address (`MeaningIndex.cs:193-194`) and indexes everything. The same holds for an embedding model whose own form is edited.

**How bad.** The text of all workspaces leaves the machine without the statement of §10.11.3 item 2. The user did type the address, but for the connection, not for the search.

### P8-4: In the user's search, stored tool results take the places of passages by meaning and are then dropped

**What the user does.** Works in a workspace where answers used web search or other tools. Searches the network's box for something by its meaning (words that are not in the text).

**What goes wrong.** Few or no passages come, although questions, answers, summaries or attachments close in meaning exist and are indexed. Fetched pages and tool results about the same topic are close in meaning too, and a long page has many chunks; they fill the best places and are then left out, and nothing takes their place.

**The path.** `PassageSearch.SearchAsync` asks for the 48 closest pieces of the workspace (`PassageSearch.cs:88`). `SqliteEmbeddingStore.WorkspaceVectorsAsync` returns every vector of the workspace (`:227-249`), including chunks of resources that are not attachments: tool results (`RunServices.cs:47-52`), unsent draft attachments, and taken-back questions. The merged list is cut to 16 (`PassageSearch.cs:122`); then `SqlitePassageStore.ChunksAsync` reads only attached resources (`:139-142`, `Attached` at `:26`) and the rest fall out at `:151-153`. The keyword half filters attached resources in its query (`SqlitePassageStore.cs:80`); the meaning half does not. No test has a tool result in the workspace.

**How bad.** Search by meaning does not show content the user has, in exactly the workspaces that use tools most, and the line under the results still says "by keyword and meaning".

### P8-5: One text the service always refuses stops the index for everything behind it

**What the user does.** Chooses an embedding model whose service refuses some text every time. The plain case: a model with a 512-token input (bge-large, mxbai-embed-large) on a server that refuses over-long input instead of cutting it. Pieces are cut at about 800 estimated tokens, plus a title.

**What goes wrong.** The pass stops at that piece, waits (1 minute, doubling to 15), and tries the same round again, for ever. Pending content is always read in the same order, so nothing behind the piece is ever indexed: later questions and answers, and all attachments. Settings show "paused" with the service's message. Searches go on, use what was indexed before, and say "by keyword and meaning".

**The path.** `MeaningIndex.EmbedAsync` turns any `ChatClientException` into a pause (`MeaningIndex.cs:283-289`); `PassAsync` returns at the first failed batch and saves nothing of that workspace's round (`:223-240`). `SqliteEmbeddingStore.PendingAsync` orders summaries, then messages, then chunks, each by workspace and time, with one limit (`:51-110`), so the next pass meets the same piece. No piece is ever skipped or marked. `MeaningSearchService` returns `Used` whenever anything in reach has a vector (`:98-102`, `:145`). The tests cover failures that pass (`MeaningSearchTests.cs:257`, `:280`), not one that stays.

**How bad.** New content never reaches search by meaning, and a search does not say so. STATUS.md tracks "a real embedding service" and batch limits as not verified; this is the code's answer to a permanent refusal, whatever the service.
