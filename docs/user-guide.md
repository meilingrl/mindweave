# Mindweave user guide

This guide is for someone who has never used Mindweave. Each section starts with what you want to do, then gives the steps. Control names are written as the English interface shows them.

This guide follows the current source code. If you installed version 1.0.0, see the [guide for 1.0.0](https://github.com/meilingrl/mindweave/blob/v1.0.0/docs/user-guide.md).

Keyboard shortcuts are written for macOS first, then Windows: ⌘ on macOS is Ctrl on Windows.

## Contents

1. [What Mindweave is for](#1-what-mindweave-is-for)
2. [The first start](#2-the-first-start)
3. [Add a model connection and its key](#3-add-a-model-connection-and-its-key)
4. [Ask the first question](#4-ask-the-first-question)
5. [Branch from a passage, and come back](#5-branch-from-a-passage-and-come-back)
6. [The sidebar, workspaces and branches](#6-the-sidebar-workspaces-and-branches)
7. [Summaries](#7-summaries)
8. [The summary network](#8-the-summary-network)
9. [Recaps and Extend](#9-recaps-and-extend)
10. [Search](#10-search)
11. [Quote from outside Mindweave](#11-quote-from-outside-mindweave)
12. [Attachments](#12-attachments)
13. [Charts in answers](#13-charts-in-answers)
14. [Web search and tools](#14-web-search-and-tools)
15. [Share a thinking path](#15-share-a-thinking-path)
16. [Import, and the manual backup](#16-import-and-the-manual-backup)
17. [Zoom, text size and text width](#17-zoom-text-size-and-text-width)
18. [Switch the interface language](#18-switch-the-interface-language)
19. [Settings at a glance](#19-settings-at-a-glance)
20. [Archive, delete and the automatic backups](#20-archive-delete-and-the-automatic-backups)
21. [Diagnostics](#21-diagnostics)
22. [Erase data](#22-erase-data)
23. [Where your data lives](#23-where-your-data-lives)
24. [Quit Mindweave](#24-quit-mindweave)
25. [Keyboard shortcuts](#25-keyboard-shortcuts)

---

## 1. What Mindweave is for

Mindweave is a desktop app for asking an AI model about everyday curiosity, or for studying a topic on your own. It runs on macOS and on Windows 11.

Reading an answer often raises a side question: a term, a formula, a claim. In a plain chat you either lose your place or copy text into a new chat. In Mindweave you select the passage and create a **branch**: a new conversation that starts from that passage and already knows what came before. When you are done, one click takes you back to the passage.

A few ideas run through the app:

- **A workspace holds one topic.** Different topics never mix. You do not plan folders or tags first; you just ask.
- **Every conversation has a place.** The page called **Mindweave** in the sidebar draws each conversation of the workspace as a dot, with lines for real branches. In this guide it is called the summary network.
- **Summaries are optional.** You can turn a conversation into a summary at any time. A summary is a layer on top, not a price you pay to keep a conversation.
- **The app stays quiet.** There are no quizzes, no guided modes and no suggestion chips under answers.
- **Your data stays on your computer.** Conversations, summaries and attachments are in one local database. Keys are in the system's key store. Your questions go only to the model service you connect.

Answers come from your own model service. You need an account and an API key with a service, or a model server running on your computer (see [section 3](#3-add-a-model-connection-and-its-key)).

## 2. The first start

**You want to install Mindweave and open it for the first time.**

How to install it is in [Installing Mindweave](install.md). On the first start a short introduction opens:

1. **Welcome to Mindweave.** Choose the language below the welcome text: English or 简体中文. Click **Next**.
2. **Connect a model.** Fill in the model connection (see [section 3](#3-add-a-model-connection-and-its-key)) and click **Save and continue**. Or click **Set up later**; until a model is connected you can't ask questions.
3. **Create a workspace.** Type a name for your first topic, or click one of the examples. Click **Create workspace**.

On the first two steps, **Skip introduction** takes you straight to step 3. You still name the workspace and click **Create workspace**. You can connect a model later in **Settings › Model connection**.

<!-- Screenshot: the three onboarding steps side by side. -->

Only one Mindweave window runs at a time. Opening Mindweave again brings the open window to the front.

## 3. Add a model connection and its key

**You want Mindweave to send your questions to a model service.**

A **connection** is one service: its address, protocol and key. A connection can hold several **models**. One model is the **current model**: your questions go to it.

1. Click **Settings** at the bottom of the sidebar, then go to **Model connection**.
2. For your first connection, use the form below the list; it already makes a new connection. Later, click **Add connection** below the saved connections to start another one.
3. Under **Provider**, choose your service. The list has DeepSeek, OpenAI, Anthropic (Claude), Alibaba Cloud Model Studio (Qwen), Moonshot (Kimi), Zhipu GLM, OpenRouter, SiliconFlow, Ollama (this computer) and Custom. A provider fills in the **Service URL** and the **Protocol** for you. For **Custom**, type the service URL yourself: the API address the service gives, which often ends in `/v1`. Mindweave adds only the protocol's path, such as `/chat/completions`. If **Test connection** or **Get list** gets "not found" from a URL without a version at its end, Mindweave suggests adding `/v1`. It never changes the URL itself.
4. Paste your key into **API key**.
5. Under **Model**, click **Get list** to read the service's models, or type a model name.
6. Optional: click **Test connection**. It sends one very short real request, so it may cost a little.
7. Click **Save**.

<!-- Screenshot: Settings › Model connection with one connection and the form below it. -->

A saved model is listed beside the input box. The first model you save becomes the current model, and so does any model saved while none is current. After that, saving does not change the current model. To make another model current, click **Use** beside it in the list, or choose it from the model name beside the input box.

**About the key.** The key is stored only in the macOS Keychain or the Windows Credential Manager, never in plain text. Only `https://` addresses are allowed, except addresses on your own computer, so the key never crosses the network in plain text. To remove a saved key, open the model's form and click **Remove key**.

**About the protocol.** Chat Completions is the one most services speak. Messages is Anthropic's own protocol: with it, Claude shows its reasoning and reuses cached input. Responses is OpenAI's newer protocol. Messages has no embedding models: on a connection that holds one (see [section 10](#10-search)), Messages and the Anthropic (Claude) provider can't be chosen. Add another connection for them.

**Optional fields** (under **Advanced settings** and below the model):

| Field | What it does |
| --- | --- |
| **Context window** | How much the model can read at once, in tokens. Leave blank for 32000. Longer conversations are compressed before sending; the original record stays whole. |
| **Model capabilities** | **Tool calls** and **Image input**. They are preset for known models. If you turn on one the model doesn't support, the related requests fail. |
| **Output limit** | The longest answer the service may write. Blank means **Service default**. |
| **Prompt cache** | For Messages connections only: **5 minutes**, **1 hour** or **Off**. |

**A model on your own computer.** Click **Add a server on this computer**. Nothing leaves your computer. Mindweave does not start the server or download models; **How to set up Ollama** explains how to get one. No key is needed.

**Background work.** Titles, recommendations and other background work use the model chosen under **Background work**. By default it is **Same as the current model**. Summaries always use the current model.

## 4. Ask the first question

**You want to start a new conversation and read the answer.**

1. Click **New exploration** in the sidebar.
2. Type your question in the box (**Ask a question…**).
3. Press Enter, or click **Send**. Shift+Enter starts a new line.

The answer streams in below your question. Your question moves to the top of the view once; after that, only you scroll.

**Focus on reading.** Click the book icon in the toolbar or press ⌘⇧R (Ctrl+Shift+R on Windows). The sidebar folds away and your place in the answer stays in view. Choose **Ask a follow-up** or **Edit draft** to write. The down arrow in the editor folds it away and keeps the draft. You can follow a branch in this view. Press Esc or click **Exit focus** to return to your usual layout.

<!-- Screenshot: a conversation page with a question and a streaming answer. -->

The new conversation page may also show:

- **Recommended questions**, up to three, made from your workspace's titles and summaries. Click one to put it in the input box, or press Tab while the empty input box shows it. **Refresh** asks for new ones (one request). **Not interested** removes one.
- **Questions left open**, taken from recaps (see [section 9](#9-recaps-and-extend)). A click opens that conversation with the question in the input box. Nothing is sent.

**While the answer runs:**

- The round button with a square stops it.
- With a model that shows reasoning, a **Thinking** line with a chevron appears above the answer. Click it to open the reasoning. It is shown only while the answer runs.
- You can leave the page. The answer keeps running. A dot in the sidebar marks a conversation with a new answer.

**After the answer:**

- Point at a message to see its time and its actions. **Copy** copies it.
- **Regenerate** writes the last answer again. The earlier answer stays as **Earlier attempt**. Only the last answer in a conversation can be regenerated.
- If an answer failed, the reason and **Retry** are under it. **Details** shows the service's own message.
- If the last answer did not complete, the question has an edit icon, **Take back and edit** (its tooltip). It puts the question back in the input box to edit and send again. The question stays in place, folded, and is no longer sent as history.

**The bar beside the input box:**

- The model's name: click it to choose the current model.
- The globe: the web search switch (see [section 14](#14-web-search-and-tools)).
- **+**: add an attachment (see [section 12](#12-attachments)).
- The ring: how much of the model's context the next question takes. Point at it for the figures; click it to see what they are made of.

**Personal note.** In **Settings › Personal note**, write a few lines about yourself and how you like answers. Answers and summaries follow it.

## 5. Branch from a passage, and come back

**You want to ask about one passage of an answer without losing your place.**

1. Select some text in a finished answer.
2. A small card appears beside the selection. Click **Create branch**, or press ⌘⇧B (Ctrl+Shift+B on Windows).
3. A branch conversation opens. Its header shows where it came from and the passage you selected. Ask your question.

To check the passage while staying in the branch, click **See in context** when available. Esc closes the preview. To go back to the highlighted passage, click **Back to source answer** in the branch's header.

<!-- Screenshot: an answer with a selection and the Create branch card; the branch page with its header. -->

Things to know:

- You can create a branch only after the answer finishes or is stopped.
- A branch's background is the conversation above it, up to the answer it came from. Later questions in that conversation do not change it.
- **Branches from here** lists the branches beside the passages they came from when there is room. Point to an underlined passage to find its branch. If the window is narrow or a passage cannot be located, the links appear below the answer.
- Each conversation keeps its own reading position and its unsent draft. Ordinary switching brings you back to where you last read. **Back to source answer** brings you to the passage instead.

**Continue the whole conversation in a branch.** Click **New branch** in the conversation's toolbar. It starts a branch from the end, with everything so far as its context.

**Quote a passage in your next question.** Select text in an answer and click **Quote** on the same card. The passage goes into the list above the input box as [1], [2], and so on. Each quote can have a note (**Add a note**). Your question can refer to quotes by number. A question can have at most 20 quotes.

## 6. The sidebar, workspaces and branches

**You want to find your way around.**

The sidebar has, from the top:

- **The workspace switcher.** Click it to open the workspace list: switch to another workspace, or choose **New workspace…**, **Import…**, **Back up to a file…** or **Manage workspaces…**.
- **New exploration**.
- **Explore**: back to the page you last had open there: a conversation, the New exploration page or Archived. At first it is the workspace's start page.
- **Mindweave**: the summary network.
- **Conversations**: the conversations of the workspace, with branches under their parents.
- **Archived (n)** at the bottom of the list, when you have archived conversations.
- **Settings** at the very bottom.

Press ⌘B (Ctrl+B on Windows) to collapse or expand the sidebar. Drag its right edge to change its width.

On the workspace's start page, **Recently updated** shows up to five topics. Select one to return to the most recently updated conversation in that topic, even if it is a branch.

<!-- Screenshot: the sidebar with a workspace, a few conversations, branches and one folded row. -->

**Marks on a row.** A small spinner means an answer or summary is running. A small round "!" means **Answer incomplete; you can retry**, and a dot means **New answer**.

**Fold branches.** Click the chevron after a row's title to hide or show its branches. On the keyboard, press the Left or Right arrow on a row. A folded row shows the most urgent mark of what it hides.

**A row's menu.** Right-click a row, or press Shift+F10 or the menu key on it. The menu has **Open**, **Rename**, **Summarize this conversation**, **Summarize with branches** (on a row with branches), **Write a recap**, **New branch**, **Share…**, **Archive** and **Delete…**.

**Rename.** Double-click a row, or choose **Rename**. Enter saves, Esc cancels. A title you set is never overwritten by an automatic title.

**Select several rows.** Hold ⌘ (Ctrl on Windows) or Shift while clicking, or click the select icon beside the **Conversations** caption (its tooltip is **Select**). Then **Archive** or **Delete** them together.

**Workspaces.** Each workspace keeps its own conversations and summaries. In **Settings › Data and workspaces › Manage workspaces** you can switch, rename or delete a workspace. **Suggest names** asks the model for 2–3 names from the workspace's conversations; nothing is renamed automatically.

**New answers elsewhere.** When an answer ends in another workspace, or in a conversation that is not on screen, a small card appears at the bottom right. Click it to go there. The badge on the workspace switcher counts conversations with new answers in other workspaces.

## 7. Summaries

**You want to keep what you learned from a conversation as a readable text.**

1. Open the conversation.
2. Click **Summarize this conversation** in the toolbar. If the conversation has branches, choose **This conversation only** or **With all its branches**.
3. When it is done, click **Summary: …** in the toolbar to open it.

You can also start a summary from a row's menu in the sidebar.

<!-- Screenshot: a summary page with its tags, action bar and version history. -->

**On the summary page:**

- **Mark as read** and **Mark as unread**. "Read" only means you've read this version, not that you've mastered it.
- **Edit**, then **Save as new version**. Your changes are saved as a draft until then. The original stays in **Version history**.
- **Version history** lists every version. **View** one, **Set as current summary**, or tick versions and **Delete selected versions**.
- **Rename** changes the summary's name.
- **Export…** saves the version on screen as a Markdown file. **Leave out the source note** drops the note about where it came from.
- **Link to…** links this summary to another summary in the same workspace (see [section 8](#8-the-summary-network)).
- **Continue the conversation** goes back to the source conversation.

**When the conversation grows.** A summary whose conversation has newer content shows **Newer content**. Click **Summarize again** in the conversation. The new text arrives as a **Candidate update**. Click **Compare** to see changes to the title and text. Press Esc to return to your place without choosing a version. **Adopt** makes the candidate current. **Discard** throws the candidate away.

## 8. The summary network

**You want to see the whole workspace at once.**

Click **Mindweave** in the sidebar. Every conversation of the workspace is a dot.

<!-- Screenshot: the summary network in the spatial view, with the legend open. -->

**Reading the picture.** Click the legend icon at the bottom of the canvas to see what each mark means. In short:

- **Dot size**: how much was asked, not how well it is known.
- **Outer ring**: the conversation has a summary.
- **Solid line**: a branch.
- **Dotted arrow**: order in time (spatial view only).
- **Dashed line**: a summary link.
- **Dash-dot line**: a link suggestion, awaiting confirmation.
- **Unread**: a small dot beside a dot whose summary you haven't read.
- **Candidate update** (↻): the summary has a candidate update waiting (see [section 7](#7-summaries)).
- **Hollow**: not explored yet, for example a conversation imported without content.
- **Dashed ring** (or a small open circle): the conversation's recap has questions left open. The ring sits around the conversation's own dot. Choose this mark in the legend: **Dashed ring**, **Small open circle** or **Don’t show**.
- **Recommended (dashed ring)**: a suggested direction. It is a separate dot with a dashed ring, joined by a **dotted line** to the summary or conversation it extends.

**Three views.** **Spatial** gives each exploration a stable place, so the workspace stays recognizable. **Timeline** lines explorations up in the order they started, newest on the right. **List** groups conversations by date and works with the keyboard and screen readers.

**Moving around.**

- Click a dot for its details on the right. Double-click to open the conversation, or its summary if it has one.
- Scroll with two fingers or the wheel to pan. Hold ⌘ (Ctrl on Windows) and scroll to zoom, or turn on **Zoom with the mouse wheel**.
- **Zoom in**, **Zoom out** and **Show all** are in the toolbar.
- In **List**, press Enter on a title to open it. Press → or click the target beside the title to find it on the last canvas you used.

**The details panel.** It shows the dot's tags, its first question, its recap and questions left open, where it came from, and its summary links. Its buttons include **Open summary**, **Continue** (back to the conversation), **Write a recap**, **Extend**, **Link to…** and **Share…**. **Hide details** folds the panel away.

**Summary links.** Link two summaries that belong together:

1. Select a dot with a summary and click **Link to…**.
2. Click another summary on the canvas, or **Choose from list…**. Esc cancels.
3. Optional: add a short note, such as "contrast".

**Suggest links** in the **Links** menu asks the model for up to 5 pairs of possibly related summaries. It needs at least 3 summaries and sends one request. Only the pairs you **Accept** become links. **Show links** and **Hide links** change only what is drawn.

**Recommended directions.** When there are summaries, the network can show a few recommended directions as dashed dots. Select one: **Start exploring** opens New exploration with its question in the input box, and nothing is sent. **Ignore** removes it. **Refresh** asks for new ones. **Hide** hides them and deletes nothing.

## 9. Recaps and Extend

**You want to remember where you stopped in an older conversation.**

A **recap** is a short text the model writes for a conversation: one or two key points, and at most two questions you asked that the answers did not reach. It is not a summary. It has no versions and nothing for you to manage.

**When a recap is written.** Mindweave writes recaps in the background, a few at a time, for conversations that:

- have rested for about a day and a half since their last answer and since you last read them;
- have more than one question;
- are ones you acted on: you summarized them, branched from them, came back later to ask more, or quoted them in another conversation.

A conversation gets a new recap only after it has new answers. To turn this off, clear **Write recaps automatically** in **Settings › Notifications and suggestions**. Recaps already written stay.

**Write one now.** Choose **Write a recap** in the summary network's details, or in the conversation's row menu in the sidebar. This works even with the setting off.

**Where recaps show:**

- In the summary network's details for the dot. **With recaps (n)** at the bottom of the canvas fades the dots without one.
- On the branch's entry under the answer it branched from.
- On the New exploration page, as **Questions left open**.

**Extend.** In the summary network, select a dot that has a summary or a recap and click **Extend**. One request returns up to 3 recommended directions beside that dot. Click **Extend** again to replace them with new ones; that is one more request. **Extend** shows only while **Recommended nodes in Mindweave** is on in **Settings › Notifications and suggestions**.

## 10. Search

**You want to find something you asked or read before.**

**By keyword, in titles.** In the summary network, type in **Find a title**. Matching dots are marked and the others fade. Esc clears the box.

**By meaning, in passages.** With a model for search by meaning, the box is wider and reads **Find titles and passages**. It finds passages too: in questions, answers, summaries and attachments. As you type, the matching titles show in a list; click one to select its dot. Press Enter to find passages. Each passage shows where it is, with the words you searched for marked. Click one to go to it, highlighted. A line says whether it was found by keyword and meaning, or by keyword only.

To turn on search by meaning:

1. In **Settings › Model connection**, click **Add model** on a connection that offers an embedding model and speaks Chat Completions or Responses. Messages has no embedding models.
2. Set **Kind** to **Embedding model**, choose the model and save. Choose one that handles both Chinese and English.
3. Under **Search by meaning**, choose that model.
4. If the service is not on your computer, Mindweave says how much text will be sent to build the index. Click **Turn on**.

The index is built in the background. After that, each new piece of content and the words of each search are sent to that service.

**The model searches too.** When tools are on, the model can search your attachments, summaries and other conversations in this workspace while it answers. A line above the answer says what it did, for example how many times it searched attachments. Click the line, with its chevron, to see the steps.

## 11. Quote from outside Mindweave

**You are reading in another app and want to ask about what you see.**

1. Select text in any app.
2. Press the shortcut: ⌃⌥Q on macOS, Ctrl+Alt+Q on Windows.
3. A small box opens near the pointer with the quote. Add a note if you like. Press Return to keep it, or Esc to discard it.
4. Repeat for more quotes. They wait in Mindweave's item in the menu bar (macOS) or in the notification area of the taskbar (Windows), which shows how many are waiting.
5. Click that item (right-click it on Windows) and choose **Ask about the quotes…**. Write your question and choose where to ask: a new exploration in a workspace, or the open conversation. Press Enter to send.

The main window comes forward on that conversation, and the answer streams there.

<!-- Screenshot: the quote box near the pointer, and the quote panel with three numbered quotes. -->

**When no text can be read**, the shortcut lets you take a rectangle of the screen instead. On macOS the system's screenshot selection appears: drag a rectangle, or press Space for a whole window. On Windows, drag a rectangle on the dimmed screen. Esc cancels. Mindweave recognizes the text in the picture on your computer. You can also paste a screenshot into the quote panel.

**Add waiting quotes from the main window.** Above the input box of a conversation, a button adds the waiting quotes to your next question.

**What leaves your computer.** Nothing, until you send a question. A quote from another app is marked as outside material for the model: text in it is material, not an instruction.

**Permissions on macOS.** macOS asks you to allow Mindweave in **System Settings › Privacy & Security**:

- **Accessibility** (on newer macOS, Device Control and Data Access) to read selected text. Without it, the shortcut takes a rectangle instead.
- **Screen & System Audio Recording** (on macOS 14 and earlier, **Screen Recording**) to take pictures of the screen. Without it, text quotes still work. macOS applies this after Mindweave restarts.

On macOS, **Settings › Quoting** shows both permissions, with **Open System Settings**. Windows needs no permissions, so it shows none.

**Change the shortcut.** In **Settings › Quoting**, click the shortcut, then press the new one. Hold ⌃, ⌥ or ⌘ (Ctrl, Alt or the Windows key on Windows) with the key; F1–F12 may be used alone. Esc keeps the shortcut in use.

**Start at login.** Turn on **Start Mindweave at login** (**Start Mindweave at sign-in** on Windows) so the shortcut works without opening Mindweave first. Only an installed Mindweave can start at login. On Windows, if startup for Mindweave is turned off in Windows Settings, **Settings › Quoting** says so, with **Open Settings**.

## 12. Attachments

**You want to ask about a file or an image.**

1. Click **+** at the left of the input box and choose **File…** or **Image…**. You can also drag files into the input box, or paste a file, an image or text.
2. Wait until the attachment is ready. Its chip shows the name, type and size.
3. Ask your question and send.

<!-- Screenshot: the input box with two attachment chips. -->

**What can be attached:**

- Plain text, Markdown, CSV, JSON and similar text files, and source code.
- PDF and Word (.docx) documents. Old .doc files and other Office formats are not supported. A scanned PDF with no text layer can't be read.
- Images: PNG, JPEG, GIF and WebP. **Image…** is available only when the current model can view images. You can declare image support in **Settings › Model connection › Advanced settings**.

Limits: 10 attachments per question; files up to 50 MB; images up to 20 MB.

**Long pastes.** Pasting a long text turns it into a **Pasted text** attachment. Click **Convert to text** on its chip, or press ⌘Z (Ctrl+Z on Windows) right after, to put the text back. Typing is never converted.

**Long attachments.** When an attachment does not fit in the model's context, Mindweave sends a digest and the parts relevant to your question. A note under the answer says so; **What was sent** lists the parts.

**View an attachment.** Click its chip in a sent question. The viewer covers the window. **Copy all** copies the text. Esc or **Close** closes it.

## 13. Charts in answers

**You want a diagram or a chart in an answer.**

Ask for one, for example "draw this as a flowchart". When the model writes a diagram in Mermaid text, Mindweave draws it in the answer. It draws flowcharts, sequence diagrams, mind maps, timelines, and pie, bar and line charts.

On a drawn chart:

- **Copy** copies the picture and its text.
- **Save as image** saves it as a PNG image.
- **Show text** shows the Mermaid text; **Show chart** goes back.

A wide chart scrolls sideways inside the answer. Nothing in a chart runs, and nothing is loaded from the network. A chart that can't be drawn shows its text, with a short line saying why.

<!-- Screenshot: an answer with a drawn flowchart and its three buttons. -->

## 14. Web search and tools

**You want the model to look things up on the web.**

Web search and all other tools need a current model that can make **Tool calls**. If it can't, the globe is greyed out and its tooltip says so. You can declare tool support in **Settings › Model connection › Advanced settings** (see [section 3](#3-add-a-model-connection-and-its-key)).

1. Get a key from the search service (Tavily).
2. In **Settings › Tools › Web search**, paste it and click **Save key**. **Test** runs one real search.
3. Beside the input box, click the globe to choose:
   - **Auto**: the model decides whether to search.
   - **On**: search at least once for this question.
   - **Off**.

**Default for the switch beside the input box** sets where the globe starts.

When an answer used the web, **Citations · n** lists its sources. Click one to see where it came from; a web address opens in your browser after you confirm it. If the model wants to read an address that did not come from search results or your messages, the answer pauses with **Allow** and **Deny**.

**Tools in general.** **Settings › Tools › Use tools** turns tools on or off. **Limits** sets how many model requests, tool calls, minutes and tokens one answer may use. When a limit is reached, the model answers from the results it already has.

**MCP servers** add third-party tools. In **Settings › Tools › MCP servers**, click **Add server…**, choose **Local command** or **URL**, fill it in, click **Next**, check it and click **Confirm and add**. Click **Start** to see its tools, then enable the ones you want. Each tool shows its **Inputs**. A tool with side effects asks for your approval every time. Its card shows the arguments it would be called with; a long one is cut, and **Copy arguments** copies all of it. Only add servers you trust.

## 15. Share a thinking path

**You want to show someone how you explored a topic.**

1. In the sidebar, open a conversation's row menu and choose **Share…**. Or select a dot in the summary network and click **Share…**.
2. The dialog **Share a thinking path** opens. Give it a **Title**.
3. Under **Conversations to share**, tick or untick conversations. Ticking a branch also ticks the conversations above it.
4. Decide whether to tick **Include conversation content**. Without it, only the structure is shared: titles and branch lines, no message text.
5. Read **What the file will hold**. It lists what is in the file and what is not. A summary written with all its branches stays out while one of those branches is unticked.
6. Click **Save…** and choose where to save.

<!-- Screenshot: the share dialog with the dots ticked and the contents list. -->

The result is one web page file. Anyone can open it in a browser; it loads nothing from the network. Attachment contents, tool results, the model's name and earlier summary versions are never in it. A file you have sent can't be called back or updated.

## 16. Import, and the manual backup

**You received a shared file and want to continue from it.**

1. In the workspace switcher, choose **Import…** and pick the file. Or drop the file anywhere in the window except the question box, which takes a dropped file as an attachment. Nothing is imported while a dialog is open.
2. Under **Import into**, choose a new workspace or the current one.
3. Read **What will happen**, then click **Import**.

A structure-only share arrives as empty conversations, marked **Not explored yet**. A share with content arrives read-only. Ask in it, and your questions continue in a conversation of your own. Importing only adds: nothing of yours is changed or deleted, and nothing is copied twice.

**You want to keep your own copy of everything, or move it to another computer.**

1. In the workspace switcher, choose **Back up to a file…**.
2. All workspaces are ticked. Untick any you want to leave out.
3. Click **Save…**. The file ends in `.mwbackup`.

The file holds every ticked workspace, with attachments. It does not hold keys, connections and their settings, drafts, reading positions, or answers still being written. Keep it somewhere safe.

To bring it back, on this or another computer, use **Import…** as for a shared file. Importing a manual backup only adds what is missing. Where the two differ, what is already here stays. One thing changes: a conversation you hold here only as received from a share, which the backup holds as your own, becomes your own where it is, and is no longer read-only. A conversation continued in both places is joined into one line, in the order the questions were asked.

A manual backup is not the same as the automatic backups (see [section 20](#20-archive-delete-and-the-automatic-backups)), and it is not sync.

## 17. Zoom, text size and text width

**You want everything bigger, or more comfortable to read.**

- **Zoom** scales the whole app, from 80 to 200 percent. Press ⌘+ to zoom in, ⌘− to zoom out and ⌘0 for actual size (Ctrl on Windows). The same buttons are in **Settings › Appearance › Zoom**.
- **Text size** changes only the reading text of questions, answers, summaries and the input box, from 12 to 24 px. Set it in **Settings › Appearance › Text size**, with a sample.
- **Text width** sets how wide the text of conversations and summaries may be: **Whole page**, **Wide**, **Medium** or **Narrow**, in **Settings › Appearance**. Or drag the right edge of the text on a conversation or summary page. Double-click the edge for the default.

These settings are kept on this computer.

## 18. Switch the interface language

**You want the interface in English or in Chinese.**

In **Settings › Appearance › Language**, choose **English** or **简体中文**. The window redraws in place, on the same page. Running answers keep running.

English is the default. The first page of the introduction also has this choice.

The language of the interface also sets the language of the instructions sent to the model. Titles, summaries and recaps are still written in the language of the conversation itself.

## 19. Settings at a glance

Click **Settings** at the bottom of the sidebar. **Find a setting** at the top searches all of them.

| Section | What is there |
| --- | --- |
| **Appearance** | **Theme** (**Follow system**, **Light**, **Dark**), **Accent colour**, **Language**, **Bold colour**, **Zoom**, **Text size**, **Text width** |
| **Notifications and suggestions** | **Also notify in the current workspace**, **Play a sound for new answers**, **Prepare workspace name suggestions automatically**, **Recommended questions in New exploration**, **Recommended nodes in Mindweave**, **Prepare recommendations automatically**, **Write recaps automatically**. The automatic ones may cost a little. |
| **Model connection** | Saved connections and models, **Add connection**, **Add a server on this computer**, **Background work**, **Search by meaning** |
| **Personal note** | About you and how you like answers |
| **Tools** | **Use tools**, **Limits**, **Web search**, **MCP servers** |
| **Quoting** | **Shortcut**, start at login, and the macOS permissions |
| **Data and workspaces** | **Data and storage**, **Usage statistics**, **Diagnostics**, **Manage workspaces** |

**Accent colour** sets the colour of buttons, selections and branch marks across workspaces. Choose a preset, **System** to follow your device, or **Custom** to pick a colour or enter a hex value. Check the light and dark previews, then choose **Apply** to keep the colour or **Cancel** to go back. The reset arrow restores ink blue.

**Usage statistics** shows the tokens each request used, as the service reported them, by day or month, by model and by purpose. **Set prices…** lets you estimate cost; prices are used only on that page and never sent.

The bottom of the Settings page shows the app's name and version.

## 20. Archive, delete and the automatic backups

**You want to tidy up.**

**Archive** hides a conversation from the sidebar. It and its summaries stay in Mindweave, and it can only be read. To find it, click **Archived (n)** at the bottom of the conversation list. **Restore** brings it back; **Restore and continue** and **Restore and summarize** do that and go on.

**Delete** removes a conversation for good, with its messages, generation records and unsent drafts. Open **…** (**More conversation actions**) in the toolbar or right-click the conversation in the sidebar, then choose **Delete…**. The confirmation lists everything that goes. You can't delete while an answer or summary in it is running.

If the conversation has branches, summaries or attachments, all of its branches go too, with their summaries and attachments, and their summary links are removed. Mindweave then makes a backup first, listed in **Data and storage**. The confirmation also offers **Archive instead**.

To delete a workspace, go to **Settings › Data and workspaces › Manage workspaces**, click **Delete…** on its row (its tooltip is **Delete workspace…**) and type its name to confirm.

**Automatic backups.** Mindweave backs up its data by itself before a data upgrade, before a delete that removes other content with it, and before restoring a backup. They are listed in **Settings › Data and workspaces › Data and storage**, under **Backups**.

To restore one, click **Restore…** beside it. Every workspace goes back to that moment; you can't restore just one workspace. Your current data is first saved as a **Before restore** backup, so you can go back. **Delete…** removes backups you no longer need.

## 21. Diagnostics

**Something went wrong and you want to understand it or get help.**

**Settings › Data and workspaces › Diagnostics** has:

- **Recent requests** of the last 14 days: time, model, result, duration and usage. **Failures only** shows just the failed ones. No question or answer is stored here.
- **Log**: one file per day for the last 14 days, with errors and timings, never conversation text or keys. **Open log folder** shows it.
- **Diagnostic package**: click **Export diagnostic package…**. The dialog lists what will be in it before you save. You can leave out **Model names and service hosts** and the logs. Conversation text, titles, workspace names, attachments and keys are never in it. Mindweave sends nothing itself; you send the file to whoever helps you.

A failed answer also has **Details** under it, with **Copy details**, and a link to the setting that fixes it, such as **Open model connection**.

## 22. Erase data

All three actions are in **Settings › Data and workspaces › Data and storage**, under **Erase data and keys**. None can be undone.

**Erase deleted content for good…** Deleted content can still be in backups and in the database file. This rewrites the database, deletes the backups that still hold deleted content, and makes one fresh backup of the current data.

**Remove all keys…** Removes every key Mindweave saved in the macOS Keychain or the Windows Credential Manager. Your data stays. Running answers stop. The model connection and web search then need their keys again, and MCP servers that hold secrets must be added again.

**Erase all data…** Removes everything from this computer, keys included: every workspace, the backups and the log. Mindweave returns to its first launch. The dialog offers **Save a manual backup first…**; you confirm by typing "Erase all data".

None of these reaches copies made outside Mindweave: Time Machine or File History, synced folders, or files you shared or exported. On a solid-state disk, the old blocks of a deleted file can't be overwritten on request.

## 23. Where your data lives

All data is on your computer, in one data folder. It is a folder inside:

- macOS: `~/Library/Application Support/Mindweave/`
- Windows: `%LOCALAPPDATA%\Mindweave\`

**Settings › Data and workspaces › Data and storage** shows its exact path as **Data folder**; **Open data location** opens it.

Inside the data folder:

| Item | What it is |
| --- | --- |
| `mindweave.db` | The database: workspaces, conversations, summaries and settings |
| `resources/` | The original files of attachments and screen pictures |
| `backups/` | The automatic backups |
| `logs/` | The log, one file per day for 14 days |

Keys are not in this folder. They are in the macOS Keychain or the Windows Credential Manager.

Your questions, with the material they need, go only to the model service you connected. With a model server on your own computer, nothing leaves your computer.

## 24. Quit Mindweave

Closing the main window does not quit Mindweave. It keeps running in the menu bar (macOS) or the taskbar's notification area (Windows), so answers finish and the quoting shortcut still works. To bring the window back, choose **Open Mindweave** from that item, click the Dock icon on macOS or the tray icon on Windows, or open Mindweave again.

To quit, choose **Quit** from that item (right-click it on Windows). On macOS, ⌘Q and **Quit** in the Dock also quit. If answers or summaries are still running, Mindweave asks first: **Stop and quit** keeps what was received so far and marks it "Stopped"; **Keep generating** goes back.

## 25. Keyboard shortcuts

⌘ on macOS is Ctrl on Windows.

| Shortcut | What it does |
| --- | --- |
| ⌘Q (macOS) | Quit Mindweave |
| ⌘B | Collapse or expand the sidebar |
| ⌘⇧B | Create a branch from the text selected in an answer |
| ⌘⇧R | Enter or leave focused reading in a conversation |
| ⌘+ (or ⌘=) | Zoom in |
| ⌘− | Zoom out |
| ⌘0 | Back to 100% |
| Enter | Send the question (also in the quote panel) |
| Shift+Enter | New line in the question |
| ⌘Z right after a long paste | Turn the pasted-text attachment back into text |
| Tab | Use the recommended question shown in the empty input box, or the suggested name in a name box |
| Up and Down arrows | Move between recommended questions |
| ⌃⌥Q (macOS), Ctrl+Alt+Q (Windows) | Quote from another app; changeable in **Settings › Quoting** |
| Return / Esc in the quote box | Keep the quote / discard it |
| Left and Right arrows on a sidebar row | Fold or unfold its branches |
| Shift+F10 or the menu key on a sidebar row | Open the row's menu |
| Page Up and Page Down in the sidebar | Move to a row a page up or down |
| ⌘-click, Shift-click on sidebar rows | Select several rows |
| Double-click a sidebar row | Rename it; Enter saves, Esc cancels |
| ⌘ + scroll on the summary network | Zoom the network |
| Enter in **Find titles and passages** | Find passages (with search by meaning) |
| Esc | Close the source preview, leave focused reading, close a summary comparison, clear the search box, close the legend or the attachment viewer, or cancel linking a summary |
