# Mindweave 1.0.0 release notes

> **Draft.** The owner sets the final version number and the release date. Until then this text is a draft and may change.

Mindweave is a desktop app for asking an AI about one topic at a time and keeping what you learn. You ask and read. Where you want to dig in, you branch off from a sentence. When it is clear, you go back. At any time you can turn a conversation into a summary. The summary network shows how all your conversations connect.

Answers come from your own model service. Mindweave has no account and no server of its own. Your conversations, summaries and attachments are stored in one data folder on your computer. Your keys stay in the system key store.

What leaves your computer: your questions and their context go to the model service you connect. If you turn them on, web searches go to Tavily, and an MCP server gets what its tools are called with. An embedding model on another computer gets the text of all summaries, conversations and attachments of every workspace once, and Mindweave asks you first.

1.0.0 is the first release of Mindweave for other people.

Labels below are given as the English interface shows them. The interface is also in Chinese.

## What you can do

### Start

- A short introduction on first start: what Mindweave is for, connecting a model, and creating your first workspace. You can connect a model later; until then you can read but not ask.
- A workspace holds one topic. Different topics never mix. Mindweave can suggest names for a workspace from its conversations.
- “New exploration” at the top of the sidebar starts a conversation. Its page offers recommended questions to begin with.
- The workspace menu, the current workspace's name at the top of the sidebar, holds “New workspace…” and “Manage workspaces…”. There you rename or delete a workspace.

### Ask and read

- Answers stream in. You can stop one and retry the last answer.
- Answers show Markdown, formulas and code. A message whose formatting cannot be drawn shows as plain text, with a line saying so; the rest of the page goes on.
- With a reasoning model, “Thinking” shows the model's reasoning while it answers. It is not saved.
- The context ring beside the input box shows how much of the model's context the next question takes. Press it to see what the context is made of. In a long conversation, earlier messages are compressed into context summaries.
- An answer keeps going when you open another conversation or workspace. A hint tells you when it ends. A sound is optional.
- “Take back and edit”: when the last answer did not complete, its question goes back into the input box to edit and send again. The old question folds into one quiet line.
- “Personal note” in Settings: up to 500 characters about you and how you like answers. Answers and summaries follow it.

### Branch off and come back

- A root conversation with all its branches is called an exploration.
- Select text in an answer and choose “Create branch”. The branch knows the passage it came from.
- “Back to source answer” takes you back and highlights the passage.
- Under each answer, “Explorations branched from here” lists its branches.
- “New branch” continues a conversation from its end, with all of it so far as context.
- In the sidebar, a conversation with branches folds and unfolds. Folds are kept per workspace.
- Rename a conversation by double-clicking it. Archive conversations and restore them.
- “Delete…” in a conversation's menu in the sidebar removes it with its branches and summaries. First a confirmation shows how much goes and offers “Archive instead”. Mindweave makes a backup before it deletes.

### Quote

- Select text in a finished answer and choose “Quote”. Quotes sit above the input box as [1], [2]…, each with an optional note. A question can be quotes alone. The model sees them as numbered material, and the answer's [1], [2]… lead back to them.
- **Quote from any application** (macOS and Windows). Select text in another application and press the shortcut: ⌃⌥Q on macOS, Ctrl+Alt+Q on Windows. A box near the pointer shows the text and where it came from. Add a note, then press Return to keep it or Esc to drop it.
- When nothing is selected, you drag a rectangle over the screen instead. Mindweave recognizes the text in the picture on your computer. A model that can see images gets the picture; otherwise it gets the text.
- Kept quotes wait in the menu-bar item on macOS, or the tray icon on Windows, with their count. From there you ask about them in a new conversation in any workspace, or in the conversation open in the window.
- Quotes from other applications reach the model marked as not trusted.
- Closing the window keeps Mindweave running. On macOS, “Open Mindweave” in the menu-bar item or the Dock icon brings it back; on Windows, the tray icon or a second launch. To quit, choose “Quit” in the menu of the menu-bar item or the tray icon.
- Settings › Quoting: change the shortcut, start Mindweave at login, and on macOS see whether the two permissions quoting needs are allowed (reading selected text, and taking pictures of the screen).
- On macOS, quoting selected text works only after you allow Mindweave under Accessibility (on newer macOS, Device Control and Data Access) in System Settings › Privacy & Security. Until then, the shortcut takes a rectangle instead. Screen pictures need Screen & System Audio Recording, and Mindweave must be opened again after you allow it. See [Install](install.md) §3.5.

### Summarize

- “Summarize this conversation” writes a summary. On a conversation with branches you can summarize it alone or “With all its branches”.
- “Summarize again” makes a candidate. The current version stays until you “Adopt” the new one.
- Edit a summary and save it as a new version. “Version history” keeps every version.
- A summary shows “Newer content” when the conversation, or a branch it covers, went on after it.
- Export a summary as Markdown.

### See how it all connects

The sidebar's “Mindweave” entry opens the summary network of the workspace: every conversation, and how they connect.

- Each conversation is a dot. Its size shows how much was asked, not how well it is known. An outer ring means it has a summary. A solid line is a branch. A dotted arrow shows order in time.
- Two views: “Spatial” and “Timeline”. Each exploration keeps its place in the spatial view.
- Select a dot to see its details: the first question, “Open summary”, “Continue”, its recap, and under “Source” the conversations it branched from.
- Recommended nodes are directions you have not explored yet. Each is a dashed ring over a pale fill, tagged “Recommended”. In its details, “Start exploring” begins a conversation from it, and “Ignore” removes it.
- “Link to…” joins two summaries with a summary link, with an optional note. “Suggest links” asks the AI for summary links you then confirm.
- “Find a title” searches conversation titles as you type.

### Come back later

- **Recaps.** For a conversation you came back to, branched from or summarized, Mindweave writes a short recap once it has rested: one or two key points and at most two questions left open. “Write recaps automatically” is on by default and may cost a little. “Write a recap” writes one at any time.
- A recap shows in the dot's details and on the branch's entry under its source answer. It is written by the AI and is not a summary.
- **Questions left open.** The “New exploration” page lists up to three of them. Click one to open its conversation with the question in the input box, unsent.
- In the summary network, a dashed ring marks a dot with questions left open. You can choose a small open circle or no mark. “With recaps” fades the dots without one.
- **Extend.** On a dot with a summary or a recap, “Extend” asks for up to three recommended nodes beside it.
- When you ask, the key points of matching recaps and the titles of matching summaries can go with your question.

### Search

- **Search by meaning** is optional. Add an embedding model under Settings › Model connection, on a connection that speaks Chat Completions or Responses, for example a local Ollama server. Then the search box of the summary network also finds passages in questions, answers, summaries and attachments. Press Enter to search passages. A passage opens where it is, highlighted.
- Without such a model, that search box finds titles only, and the model's own searches work by keyword.

### Attachments, tools and the web

- **Attachments.** “Add attachment” in the input box takes files and images: PDF, Word (.docx), plain text and Markdown, CSV and TSV tables, code and images. Excel, PowerPoint and the old .doc are not supported. A PDF with no text in it, such as a scan, is refused. A file may be up to 50 MB, an image up to 20 MB. A long paste becomes an attachment. A question takes up to 10. When an attachment is too long for the model, only the parts relevant to the question are sent, and the answer says so.
- **Local tools.** The model can search your attachments, your summaries and the other conversations of the workspace. Its steps show above the answer.
- **Web search.** With a Tavily key in Settings › Tools › Web search, the model can search the web and read pages. The globe switch beside the input box is Auto, On or Off. Answers give numbered citations. Before the model reads a URL that was not in the search results or your messages, it asks you.
- **MCP servers.** Settings › Tools › MCP servers adds a local command or a URL. You enable its tools one by one, and Settings shows each tool's inputs. A tool with side effects asks every time; “Copy arguments” on its card copies what it would be called with.
- **Charts.** When an answer holds a Mermaid diagram, Mindweave draws it itself: flowcharts, sequence diagrams, mind maps, timelines, and pie, bar and line charts. Nothing in it runs, and nothing is loaded from the internet. Copy it, save it as a PNG image, or show its text.

### Models and connections

- Settings › Model connection holds several connections, each with its models. Presets: DeepSeek, OpenAI, Anthropic (Claude), Alibaba Cloud Model Studio (Qwen), Moonshot (Kimi), Zhipu GLM, OpenRouter, SiliconFlow, Ollama (this computer), and Custom.
- Three protocols: Chat Completions, Messages and Responses.
- A model server on this computer needs no key. “Add a server on this computer” fills in Ollama's address and lists its models.
- Pick the model beside the input box. Each answer names the model that wrote it.
- Background work (titles, names, recommendations, link suggestions, recaps, compression, attachment digests) can go to another model. Summaries always use the current model.
- “Test connection” checks a connection. A failure says what failed, what to do, and links to the setting that fixes it.
- Each model has a “Context window”; left blank, it counts as 32000 tokens. Under “Advanced settings”: “Model capabilities” (tool calls, image input), an output limit, and the prompt cache for Messages connections.
- Settings › Data and workspaces › Usage statistics shows tokens by day, month, model and purpose. Enter unit prices to see an estimate of the cost.

### Share and back up

“Import…” and “Back up to a file…” are in the workspace menu at the top of the sidebar.

- **Share a thinking path.** “Share…” in a conversation's menu in the sidebar, or in a dot's details in the summary network, saves one HTML page anyone can open in a browser. By default it carries only the structure, with no message text. You can choose to include the questions, answers and summaries. A summary written with a branch you did not tick stays out. A file you have sent cannot be called back or updated.
- **Import a share.** “Import…” opens a shared file; you can also drop the file on the window. A structure-only share arrives as empty conversations, drawn as hollow dots; ask in one to start your own. A share with content arrives read-only; ask at its end to continue in a conversation of your own.
- **Manual backup.** “Back up to a file…” saves the ticked workspaces as one `.mwbackup` file, with attachment originals and a readable page per workspace. “Import…” of a backup only adds, with one exception: a conversation you hold here only as received from a share, which the backup holds as your own, becomes your own and is no longer read-only. The same conversation continued on two computers is joined by time.

### Look and language

- Interface in English or Chinese, chosen on the first screen or in Settings › Appearance. Prompts follow the interface language.
- Light, dark or follow the system. A colour for bold text.
- Zoom the whole app from 80 to 200 percent with ⌘+, ⌘− and ⌘0 (Ctrl on Windows).
- Text size of questions, answers and summaries from 12 to 24 px, and a text width of Whole page, Wide, Medium or Narrow. You can also drag the edge of the text.
- “Find a setting” searches Settings.

### Keep your data safe

- Mindweave backs up its data automatically before a data upgrade, before a delete that removes other content with it, and before a restore. Settings › Data and workspaces › Data and storage lists the backups and restores them.
- “Erase deleted content for good…” rewrites the data without deleted content and removes the backups that still held it.
- “Erase all data…” takes Mindweave back to its first start, keys included. It offers a manual backup first.
- “Remove key” and “Remove all keys” take keys out of the system key store.
- Settings › Data and workspaces › Diagnostics lists the requests of the last 14 days with their failure details. You can export a diagnostic package; the dialog shows what it holds before anything is written, and keys are never in it.
- If the data cannot be opened, a recovery page says why and offers the backups. Mindweave never overwrites your data with a backup by itself.

## Platforms

| Platform | In 1.0.0 |
| --- | --- |
| macOS 15 or later, Apple silicon | Supported; the main platform. The build is signed with Mindweave's own certificate, not with an Apple Developer ID, and is not notarized by Apple, so macOS blocks it at first: see [Install](install.md) |
| Windows 11, x64 | Supported. `Mindweave.exe` is not code-signed, so SmartScreen asks on first start, and Smart App Control can block it: see [Install](install.md) |
| Linux | Not supported. Among other things, Mindweave has no key store there, so it cannot save keys |

Mindweave has no account, sync or free trial. Bring conversations to another computer with a manual backup.

## Known limits

- **Updates.** Mindweave does not check for new versions. New versions are on the Releases page; see [Install](install.md) §6.
- **You pay your own model service.** Answers, summaries and the optional background features use your model service and may cost a little. Each such setting says so.
- **Web search** uses Tavily only, with your own key.
- **MCP servers** that need sign-in (OAuth) are not supported.
- **The service URL** is used as typed: Mindweave adds only the protocol's path, such as `/messages`. Many services need the URL to end in `/v1`. When “Test connection” or the model list gets “not found” from a URL without a version at its end, Mindweave suggests adding `/v1`; it does not change the URL.
- **A chat model** whose context window is below 4,096 tokens is refused, with the reason in its settings.
- **Search by meaning** has no cut-off for weak matches, so its list nearly always fills up. The last passages can be loose matches.
- **Quoting on Windows.** On a keyboard layout with AltGr, Ctrl+Alt+Q is the same keys as AltGr+Q, so the shortcut takes that character from typing. Choose another shortcut in Settings › Quoting. An application run as administrator does not give its selection; the rectangle opens instead. Text recognition uses the languages installed in your Windows profile.
- **Quoting on macOS.** A shortcut with ⌘ that one of Mindweave's own menus also uses runs that menu command instead.
- **Bold text on Windows** draws at regular weight in its colour, since the Chinese system font there has no medium weight.
- **Keys on Windows** longer than 2,560 bytes do not fit in Windows Credential Manager. Mindweave refuses them and says why.
- **Copies do not follow later changes.** A question taken back after its conversation was shared or backed up stays as it was in that file. A quote taken in a received conversation does not lead back to its passage from your continuation.
- **Imported shares.** In an imported share, steps of “Search conversations” show as general tool steps. What a received summary covers is taken from the file, so a crafted file can hide that the summary has newer content.
- **Very large summary networks.** A root's title can lie over one of its branch lines. In a very spread-out workspace an exploration can, rarely, move from its place.
- **A very small window** can be covered by many new-answer hints at once.

## Install

See [Install](install.md).

## Upgrading from an earlier version

If 1.0.0 is your first Mindweave, you can skip this section. It is for people who used Mindweave before.

Your data upgrades by itself the first time 1.0.0 opens it.

- A page says “Upgrading data … a backup is made first”. Afterwards one notice names the new data format version and where the backup is: Settings › Data and workspaces › Data and storage. Mindweave keeps the five newest of these backups.
- Data from any earlier version upgrades in one go.
- If something goes wrong, the whole upgrade is undone. The data stays as it was, the backup is kept, and a recovery page explains what happened.
- Once upgraded, the data cannot be written by an older Mindweave. An older version says the data is from a newer version and leaves it alone. To go back, restore the backup from before the upgrade. A backup restored in 1.0.0 is upgraded again, as at start.
- 1.0.0 opens the data folder and the keys that an earlier Release build of Mindweave used on the same computer, such as one you made with `dotnet publish`. Any other build keeps its data and keys in a place of its own. To bring that work over, use “Back up to a file…” there and “Import…” in 1.0.0. Then add your model connections and their keys again, and your tool settings and MCP servers.
- A manual backup file carries workspaces, conversations, attachments and summaries. It does not carry keys, connections and their addresses, model and tool settings, MCP servers, preferences or usage statistics. Recaps (with their questions left open), the places of explorations in the spatial view, folds, drafts and recommendations do not travel either. Recaps can be written again after the import. A backup file made by a newer Mindweave is refused.
- On macOS, System Settings treats 1.0.0 as an app of its own, so allow its quoting permissions again ([Install](install.md) §3.5). If an earlier Release build saved keys, the keychain may ask once for your login password for each of them ([Install](install.md) §6).

## Licence

Mindweave is open source under the [Apache-2.0](../LICENSE) licence.
