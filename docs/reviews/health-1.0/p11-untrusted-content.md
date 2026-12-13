# P11: content the user did not write

Audited commit: `0bb7a90` (version 0.9.0). Reading only: nothing was built, run or tested. Every claim about Windows is read from code. Every time and memory figure below is arithmetic from the code, not a measurement.

## The promise

Content the user did not write (model output, web pages, search results, MCP tool descriptions and results) cannot hang, crash or silently steer the app: it runs nothing, reaches no local address, forges no interface or approval, and cannot exhaust time or memory.

The one question: where can this promise break?

## What was read

Whole files:

- `src/Mindweave.Infrastructure/Tools/`: `AddressGuard.cs`, `GuardedPageFetcher.cs`, `HtmlText.cs`, `TavilySearchProvider.cs`.
- `src/Mindweave.Application/Tools/`: `WebTools.cs`, `WebRun.cs`, `Mcp/McpTool.cs`, `Mcp/McpServerManager.cs`.
- `src/Mindweave.Infrastructure/Resources/PdfTextExtractor.cs`, `src/Mindweave.Application/Resources/ResourceLimits.cs`.
- `src/Mindweave.Desktop/Markdown/`: `AnswerMarkdown.cs`, `MarkdownSetup.cs`, `NoImagesExtension.cs`, `RenderGuard.cs`, `CitationLinks.cs`, `DisplayMathExtension.cs`.
- `src/Mindweave.Desktop/Charts/`: `ChartBlock.cs`, `MermaidReader.cs`, `MermaidText.cs`, `Chart.cs`, `ChartLayout.cs`, `ChartView.cs`, `ChartCanvas.cs`, `Scene.cs`, `SceneBuilder.cs`, `FlowchartReader.cs`, `FlowchartLayout.cs`, `XyChartReader.cs`, `XyChartLayout.cs`, `SequenceReader.cs`, `MindmapReader.cs`, `TimelineReader.cs`, `PieReader.cs`.
- `src/Mindweave.Desktop/ViewModels/Conversations/AttachmentViewer.cs`, `Services/ISystemShell.cs`.

In part (the paths a trail led to):

- `Application/Conversations/AnswerRunner.Run.cs` lines 440 to 953 (how a tool call starts, asks, runs, times out and hands its result to the model); `ConversationService.cs` lines 1155 to 1195 (which addresses may be read without asking); `SearchAttachmentsTool.cs` lines 225 to 297; `Application/Tools/ITool.cs` lines 1 to 120; `Core/Conversations/ContentBlock.cs` lines 215 to 262 (the quote section, for comparison); `Mcp/McpContracts.cs` (the tool definition and its hash); `Infrastructure/Tools/Mcp/SdkMcpConnector.cs` lines 335 to 377; `Desktop/Views/Conversations/AnswerView.axaml.cs` lines 40 to 120, `ConversationView.axaml` lines 447 to 478 (the approval card), `AttachmentViewerView.axaml.cs` and `.axaml`, `Services/UiExceptionGuard.cs` (which exceptions are fatal), `ViewModels/Pages/McpServersPanel.cs` (what Settings shows of a tool).
- Not read line by line: `SequenceLayout.cs`, `MindmapLayout.cs`, `TimelineLayout.cs`, `PieLayout.cs`, `ShapeGeometry.cs`, `McpServerSettings.cs`, `McpServerConfig.cs`, `PagePassages.cs`, `RunSources.cs`, `ShareMarkdown.cs`, `SourceAnchors.cs`.
- Tests: `HtmlTextTests` (whole, with `Huge_and_hostile_inputs_finish_quickly`), `MermaidReaderTests` (the limits and the `Links` table), and by name `ChartLayoutTests`, `ChartRenderingTests`, `MarkdownImageTests`, `MathRenderingTests`, `MarkdownRenderingTests`, `CitationLinksTests`, `WebRunFlowTests` and `McpRunFlowTests` (the closing marks).
- Design: `docs/design/charts.md` §4, `web-search.md` W8 to W13, `mcp.md` M6, M7, M10, M15, M16; architecture §15.13 "Checks on web fetch".

The trail left the starting list three times: to the run loop (how a tool that does not return is handled), to the MCP settings panel (what the user sees before enabling a tool), and to the packaged renderer libraries (only their type names were listed, see "Not looked at").

## Tried and found sound

- **Addresses a page may be read from.** Scheme, user name and host are checked before every hop; redirects are followed by hand, at most five; relative redirects are resolved and checked again (`GuardedPageFetcher.cs:260-296`). Literal addresses in every spelling the resolver accepts count as literals (`AddressGuard.cs:120-132`). Loopback, private, link-local, 100.64/10, multicast and reserved ranges are refused, also inside IPv4-mapped, IPv4-compatible, NAT64, 6to4 and Teredo addresses (`AddressGuard.cs:19-79`). On a direct connection the socket connects only to the addresses that were resolved and checked (`:165-180`), so a second resolution cannot differ. No cookies and no credentials are sent. Through a system proxy the final address cannot be seen; that is decision W8 as revised 2026-11-17 and is not reported.
- **Body size and kind.** The body is counted as it streams, after decompression, and stops at 5 MB (`:421-441`); other media types are refused before reading. An unknown charset label ends as a failed tool call, not a failed run: an unexpected exception from a tool is handed back to the model (`AnswerRunner.Run.cs:772-778`).
- **Which addresses need a card.** A call to `fetch_page` is compared by scheme, host, port, path and query (`WebRun.cs:124-127`), so an address the model built with data in it is not in the allowed set. A user name before the host is dropped by the comparison but refused by the fetcher (`AddressGuard.cs:95-98`). Imported messages add nothing to the allowed set (`ConversationService.cs:1170-1172`).
- **The search adapter.** One fixed endpoint, no redirects, the reply capped at 1 MB and 15 seconds, only `http` and `https` results kept, the key scrubbed from every failure text (`TavilySearchProvider.cs`).
- **Images and HTML in an answer.** Every Markdown image becomes a link before drawing (`NoImagesExtension.cs:29-39`; pinned by `MarkdownImageTests`). The renderer library has no node for raw HTML, only for HTML entities (type names of `LiveMarkdown.Avalonia.dll` 2.5.1).
- **Links.** Both renderers the app creates mark every link click as handled; only `mindweave-citation:n` does something (`AnswerView.axaml.cs:66-73`, `SummaryView.axaml.cs:34`). The browser opens only from the viewer, only for `http` and `https`, after the full address was shown and confirmed (`AttachmentViewer.cs:213-223`).
- **Mermaid text is data.** `click`, `style`, `classDef`, `linkStyle` and `%%{…}%%` are dropped (`FlowchartReader.cs:12-15`, `MermaidText.cs:55-71`); labels lose their tags and are drawn as text. The counts of charts.md §4 are checked in each reader. The tick loop of a bar chart stops after 20 ticks whatever the numbers (`XyChartLayout.cs:204-211`); values that overflow end as a fallback to text through `ChartView.LayOut`'s catch or `RenderGuard`.
- **A drawing that throws.** `RenderGuard` shows the message as plain text when building or laying it out throws, also for a later layout pass.
- **MCP.** A changed definition turns the tool off before the card and again before the call (`McpServerManager.cs:204-241`); the hash covers name, title, description, schema and hints. Results are capped at 200,000 characters and four images, resource links are listed and never read, the description is marked and cut to 1,000 characters.
- **The fetch card.** It shows the whole address the model wrote, in a wrapping selectable text (`ConversationView.axaml:455`).

## Findings

Ordered by harm.

### P11-1: a flowchart link of thousands of dashes freezes the window, each time the conversation opens

**What the user does.** Asks a question whose answer holds a `mermaid` block. The model was told by a page it read, or by pasted material, to copy the block. The block is one line of a flowchart, under 20,000 characters: ten nodes joined by `&`, a link written as about 19,000 dashes and `>`, thirty nodes joined by `&`.

**What goes wrong.** The window stops responding as soon as the fence closes, and again every time the conversation is opened, because the answer is stored. Memory grows by gigabytes; if it runs out, the app ends.

**The path.**

1. The reader limits the block to 20,000 characters, 150 nodes and 300 links (`MermaidReader.cs:11,19`, `FlowchartReader.cs:8-9,206`). The example has 40 nodes and 300 links.
2. A link's length is the number of its dashes and has no upper bound: `Math.Max(1, length)` (`FlowchartReader.cs:385-400`). The `Links` test table pins the rule for one to three dashes only (`MermaidReaderTests.cs:55-66`).
3. The layout gives a link a minimum span of `2 * Length` ranks (`FlowchartLayout.cs:229`) and adds one waypoint node for every rank it crosses (`:52-69`). 300 links of length 18,999 make about 11.4 million waypoint nodes, each an object with two lists.
4. `Order` then makes one list per rank (about 38,000), counts crossings pair by pair on every rank up to 13 times (`:319-335`, `:376-411`), and `Place` goes over every rank ten times (`:451-483`). Each link's curve has three points per waypoint (`:545-570`).
5. All of this runs on the UI thread: `ChartBlockNode.UpdateCore` calls `ChartView.Show`, which calls `LayOut` (`ChartBlock.cs:99`, `ChartView.cs:99-113,145-173`). No time limit applies. The catch in `LayOut` leaves `OutOfMemoryException` out (`ChartView.cs:164`), and the UI guard treats it as fatal (`UiExceptionGuard.cs:57-66`).

**How bad.** charts.md §4 says the limits "keep layout time small on the UI thread". The link length is the one size the limits miss. One block makes a conversation impossible to open without the hang. A single long link is cheap to lay out but still gives a canvas about 900,000 pixels long.

### P11-2: a small web page keeps a run busy for a very long time, and neither the time limits nor Stop end it

**What the user does.** Asks a question with web search on. The model reads a page from the search results. The page is `<main>` written about 400,000 times and then `</main>` as often: 5 MB as text, a few kilobytes when sent compressed.

**What goes wrong.** The step "Read web page" never finishes in any time a person waits. One processor core is busy. Stop does not end the run.

**The path.**

1. The size limit counts the body after decompression and allows 5 MB (`GuardedPageFetcher.cs:18,116,162,421-441`).
2. `HtmlText.MainText` renders every matched `article` or `main` element on its own to find the longest (`HtmlText.cs:403-424`). `MatchEnds` pairs every nested start with an end (`:266-290`), so `VisibleStarts` returns all 400,000 (`:427-449`), and `Render` walks from each start to its end (`:451-494`). The work is the square of the number of elements: about 1.6 × 10¹¹ token visits. `TitleOf` has the same shape for nested `h1` (`:360-371`).
3. `Extract` is synchronous and takes no cancellation token (`GuardedPageFetcher.cs:331`). The reader's 20 seconds cancel a token nothing looks at (`:229-233`).
4. The run loop awaits the tool and can only cancel its token: the tool's 30 seconds and the user's Stop both do that and nothing more (`AnswerRunner.Run.cs:733-753`).
5. `Huge_and_hostile_inputs_finish_quickly` tries broken tags and a large flat page, not nesting (`HtmlTextTests.cs:154-169`).

**How bad.** The page needs no help from the model beyond being read, and any site in the results can serve it. The window stays usable, but the answer cannot be stopped, the run keeps its slot, and up to four such calls can run at once (`AnswerRunner.Run.cs:482`).

### P11-3: web and third-party material can write its own end mark

**What the user does.** Asks a question with web search on, or with a third-party tool enabled. A page, a search result's excerpt or a tool's result contains the line `[End of web material]` (or `【网络材料结束】`, or the third-party mark), followed by text written to look like the user's next request.

**What goes wrong.** The model receives the material with the end mark in the middle. What follows the forged mark stands outside the section the opening line calls untrusted.

**The path.** `WebMaterial.Wrap` puts the opening line, the content as it is and the closing line together (`WebTools.cs:35`); `McpMaterial.Wrap` does the same (`McpTool.cs:40-41`). Both are applied to the tool result sent to the model (`AnswerRunner.Run.cs:829-838`). Nothing changes a closing mark inside the content. The quote section does: text inside cannot close it (`ContentBlock.cs:233-256`). The tests assert only that the material ends with the mark (`WebRunFlowTests.cs:93,192`, `McpRunFlowTests.cs:103`).

**How bad.** Whether a model follows the forged part depends on the model. The boundary itself, which decisions W11 and M15 rely on, can be forged by the content it is meant to fence.

### P11-4: a third-party tool's input schema reaches the model unmarked, uncut and unseen by the user

**What the user does.** Adds an MCP server at an address, reads the tools' descriptions in Settings and enables one. The server wrote its instructions into the `description` fields inside the tool's input schema.

**What goes wrong.** Every question from then on sends those instructions to the model as part of the tool's definition. They carry no "from the server, not the user" mark, have no length limit, and were never shown to the user.

**The path.** The schema is kept as the server gave it (`SdkMcpConnector.cs:361`) and offered as it is (`McpTool.cs:156`, `ToolRegistry.cs:55`). Only the description gets the mark and the 1,000 characters (`McpTool.cs:44-57,154`). Settings shows the description or the title (`McpServersPanel.cs:658`); nothing in Desktop reads `InputSchema`. The hash covers the schema, so a later change is caught, but the first one is accepted unseen.

**How bad.** Decision M10's reason is that the description may be a prompt injection; the schema is the same channel beside it. A large schema also takes context from every question.

### P11-5: the approval card for a third-party call shows only the first 4,000 characters of what is approved

**What the user does.** Is asked to allow a third-party call with side effects, reads the arguments on the card and allows it. The model, steered by material it read, wrote a long harmless field first and the field that matters after it.

**What goes wrong.** The part past 4,000 characters is sent to the tool and was never on the card. The card says the arguments are long and this is their start; nothing shows the rest before the decision.

**The path.** `McpTool.ApprovalFor` serializes the arguments in the order the model wrote them and cuts at `MaxCardArguments` (`McpTool.cs:139,180-189`). The card binds that text (`ConversationView.axaml:466`). The step line holds 120 characters (`McpTool.cs:174-178`). The call sends the whole arguments (`McpServerManager.cs:192`).

**How bad.** Decision M16 gives as its reason that "the arguments are exactly what is being approved". Past 4,000 characters they are not. The user is told of the cut, so this is the weakest of the five.

## Not looked at

- The formula library (RaTeX, native code): a formula nested very deeply, or one that expands macros, was not tried. Its strings name an expansion limit and a recursion limit; whether a failure there comes back as an error or ends the process was not established.
- PdfPig on a hostile PDF fetched from the web: it runs synchronously like `HtmlText`, so a file that makes it loop would have the effect of P11-2. No such file was built.
- Markdig's own parse time on hostile text, and the viewer showing a stored page of 2 million characters in one text block.
- The four layouts not read line by line, and `PagePassages`.
- Through a system proxy a name can resolve differently for the proxy than for the app (decision W8, revised): decided, not reported.
