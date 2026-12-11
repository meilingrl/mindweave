# For the owner: what this branch changes in the requirements, the architecture and the decisions

Branch `task/fix-findings`, every change since `def1c0e` (rounds 1 to 5) to `docs/requirements.md` (v0.59 to v0.81), `docs/architecture.md` and `docs/design/decisions.md`. Grouped by question of the list of 2026-12-09. Each change is given as the sentence before and after; a new sentence has no "before". The revision history (§14) gains one entry per version and is not repeated here.

Every change here is agreed; none waits for a yes. The owner answered questions 16, 20, 22 to 28 and 55 on 2026-12-11; 13, 18 (b, narrowed) and 34 on 2026-12-10 ("Keep them all"); 7 (a), for health finding P2-3, on 2026-12-10; and, after round 3, on 2026-12-11, question 24 (b), question 28 in the owner's own words, and the recommendations of every other open choice; and, after round 4, on 2026-12-12, every choice round 4 left open ("Yes, merge it", to "Accept the looks and my seven recommendations, then merge?"). Round 4's and round 5's changes are each in their own part, after rounds 1 to 3. Proposal v0.61 (question 16 (a)) was reverted and is not here.

## Agreed in rounds 1 to 3

### Question 13: a share leaves out a summary written with an unticked branch (v0.60, `36d8bab`)

- §10.7, the "Summary" row of what a share holds. Before: "The current version; history versions and candidates are left out". After: adds "A version written with branches (§10.10.6) is left out while any of those branches that still exists is unticked; the conversation then has the mark that one exists, as without content."
- §10.7, what a share keeps. Before: "a summary link between two shared conversations, with its note only when content is included." After: "… only when content is included and both summaries are in the share."
- §10.7, the dialog. New: "With content, it also names each conversation whose summary is left out."
- Its history entry said "(proposal)"; marked agreed in `907744d`. The open part of the question, the conversation's name, is in round 4 (U05).

### Question 16 (b): a picture keeps the window in front, and the box can clear it (v0.63, `7343687`)

- §10.11.1 "Quoting from outside" item 4. New, after "Both are shown under the quote and sent with it.": "For a picture they are the application and window in front when the shortcut was pressed, which the rectangle need not cover: the box shows them, and the user can clear them before keeping. A picture cleared so, or taken with no application in front, is kept as from the screen, and a pasted screenshot as from the clipboard. Such a picture is shown, sent and shared as a screen picture, with no application."

### Question 18 (b, narrowed): a reply the time limit cuts after more than a short line is the answer, stopped (v0.62, `92fb5b9`)

- §10.4.4 item 3. New: "When the time limit is reached while the model is still writing a reply before the last one, and that reply has more than a short line of text (about 100 tokens), the text is the start of the answer: the answer ends as “已停止” (Stopped) with the reason stated, and no last request is sent … A reply with a short line or less goes to the last request as above: the line may be one written before a tool call, … and it stays in the answer."
- Architecture §15.5 item 4. New: the same rule, pointing to `agent-loop.md` §1.2.
- Its history entry said "(proposal)"; marked agreed in `907744d`.

### Question 20 (b): an older recap's open questions say they may have been answered (v0.66, `8dd14a3`)

- §10.10.3. New bullet: "While the conversation has a complete answer that stands (§6.2) newer than its recap, the recap's questions stay listed, each with the note “之后可能已经回答过” (may have been answered since): here, on a branch's entry (§10.10.2) and in the summary network's details (§10.10.4). Nothing guesses which of them was answered, and they stay open: the mark on the dot does not change."

### Question 22 (a): two quoting sentences say what is built (v0.64, `2fa4c19`)

- §10.11.1 "In the conversation and for the AI" item 3. Before: "the quote is kept and marked as not sendable to this model, with the reason." After: "the quote is kept, and sending it to this model is refused, with the reason."
- §10.11.1 "Permissions and failures" item 5. Before: "quotes are kept and sending is off, with the reason." After: "quotes are kept, and sending is refused, with the reason."

### Question 23 (a): "Say clearly what was sent" matches its detailed rules (v0.68, v0.74)

- §10.4.1. Before: "The user should be able to know which content was given to the AI or to external services (§9.4): whether an attachment was sent as full text, as relevant parts or as a digest; and, for every outbound request during a run (model, search, web fetch, third-party tools), to whom it went and what was sent. All of this is visible in the step details."
- After: "The user should be able to know which content was given to the AI or to external services (§9.4). The details of an answer name the model and connection its question went to (§10.11.2 item 7). When the question's own attachment was not sent whole, a note below the answer says so; the context details list how each earlier attachment goes (§10.4.3). In a run, the step details have one line per tool step: the tool and its input, such as a web fetch's URL or a third-party tool's server, tool and arguments (§10.4.4, §10.4.5, §10.4.6). When a step fails, its failure details (§10.8) also name the service it was sent to, the run step's target (architecture §15.3). Model requests have no line of their own in the step details; each one counts in the usage statistics (§10.4.4)."

### Question 25 (b): chapter 11's last table split by section (v0.69, v0.75)

- Chapter 11. The table headed §10.7 also held the rows of §10.9 and §10.11. New headings, no row's words changed: "Answer and summary writing acceptance (v0.32, §10.9 …)", "Quoting acceptance (v0.34, §10.11.1 …)", "Model connections acceptance (… §10.11.2 …)", "Search by meaning acceptance (… §10.11.3 …)", "Prompt caching acceptance (… §10.11.4 …)".
- New sentence after the tables: "The acceptance of §10.8 is in Security, diagnostics and upkeep §2.7 and, for erasing all data, §2.4.1; that of §10.10 is in Return and review under "Acceptance scenarios"."

### Question 26 (a): a question taken back is not later content of a summary (v0.67, v0.72)

- §7.1. New: "A question taken back and its attempts are not later content, in the conversation or in a covered branch (§10.10.6), since a summary leaves them out (§6.2)."
- §10.10.6. Before: "… when any covered branch has finished messages after its fixed range". After: "… finished messages that stand after its fixed range (§7.1)".
- Architecture §8, node marks. Before: "has later content = the source conversation has finished messages after the range covered by the current version." After: "… finished messages that stand after the range … (a question taken back and its attempts do not count; requirements §7.1)."

### Question 27 (a): a third-party tool's input schema is cut, and Settings show it (v0.65, v0.71)

- §10.4.6 "Servers and tools" item 1. Before: "name, the description the server gives, and whether the tool declares itself read-only." After: "… read-only, and its inputs, each with everything the model gets about it: the description the server gives of it, and its allowed, fixed or default values and the pattern it must match, cut as in “When they are offered” item 3. The inputs are shown whether the tool is on or off, so they can be read before it is turned on."
- §10.4.6 "When they are offered" item 3. Before: "a note that the description is not a request from the user." After: "… that the description and the input descriptions are not a request from the user." New: "Of its input schema the model gets only what says what to send: names, standard types and formats, structure and limits, allowed, fixed and default values, patterns, and the server's descriptions and titles. Comments, examples and keywords of the server's own are left out, and so is an input whose name is longer than 64 characters. The server's text in the schema … is 1,000 characters in all: a value or a pattern that does not fit is left out whole, never cut, and descriptions and titles are cut as the description is. The definition recorded on enabling stays whole, so a change to the schema is still caught."

### Question 28 (a): no change

W03 was blocked (an approval card with every argument freezes on one long run). The owner's answer of 2026-12-11 replaced (a); its changes are in round 4.

### Question 55 (a): the output limit's note mentions reasoning (v0.73, `e8369f2`)

- §9.6. Before: "The setting says in one line what it does and when to change it (raise it when answers are often cut off; lower it for shorter answers or lower cost), and an info icon beside it explains the details on hover." After: "An info icon beside the setting explains it on hover: what it does, and that a reasoning model's thinking usually counts toward the limit too, so a limit set too low may leave the model no room to answer. When the limit leaves an answer empty, the failure says to raise it."
- Decisions D-029. New: "Since the copy audit of 2026-12-06 the short explanation is gone: the icon's tooltip says it all, including that a reasoning model's thinking usually counts toward the limit."

### Question 7 (a), health finding P2-3: what a writer may add within one format version (`9c615ad`)

- Architecture §16.2. Before: "A reader refuses a higher major format version; within one major version only optional fields are added." After: "A reader refuses a higher major format version. Within one format version, a writer may add optional fields, block kinds and stored names; a reader that meets a block kind or stored name it does not know refuses the file as made by a newer Mindweave. A change an older reader would read wrongly, such as a field whose meaning changes or that goes, raises the version."

### Question 34 (a): CI checks the performance classes only (`311221c`)

- Decisions D-051. New item: "the hosted CI runners change hardware from run to run, so no baseline is recorded for them. CI checks the classes only, and the 25% comparison runs on the development Mac."
- The item said "proposed and not yet answered"; marked agreed in `907744d`. It went in with code (U38's follow-up), not in a commit of its own.

### Question 24 (b): seven requirement and four architecture sentences take what is built (v0.70, `4eb10eb` and `b727039`; agreed 2026-12-11, marked in `ec15abe`)

Until the owner's yes of 2026-12-11 this group waited apart. Nothing in the code changed with the sentences; X04 then made Settings follow §10.11.3 item 1.

- §6.2 item 2. Before: “创建分支会话” (Create branch conversation). After: “创建分支” (Create branch), the button's words.
- §6.4 item 1. Before: “总结当前会话” (Summarize current conversation). After: “总结此会话” (Summarize this conversation).
- §7.1. Before: "unread and candidate update are shown on the dot of the summary's conversation, beside its summary ring". After: "unread is shown on the dot …, beside its summary ring, and a candidate update as “↻” after the dot's title, so it hides with the titles when the network is zoomed out".
- §9.5. Before: "After the first release there is also deleting a single summary link (§10.3.3), which … does not touch lineage, conversations or summaries." After: "After the first release two more come: deleting a single summary link …; and “清除全部数据” (Erase all data, §10.8), which removes every backup with the data, so it makes no backup and offers to save a manual backup first."
- §10.4.2, the phase table. Before: phase 2 "with only two local tools: search attachments, search summaries". After: "with three local tools: search attachments, search summaries, search conversations".
- §10.8 item 4. Before: the request list "lists recent requests with … duration, failures first". After: "… duration. It opens on failures only; a switch shows all."
- §10.11.3 item 1. Before: "an embedding model on any saved connection." After: "an embedding model on a saved connection that speaks Chat Completions or Responses; the Messages protocol has no embeddings."
- Architecture §3.2. Before: "a parent conversation, a message it branched from and a quoted selection". After: "… and, unless it is a continuation, a quoted selection".
- Architecture §3.3 point 1. New: "a continuation has no passage and leaves from the end of its parent."
- Architecture §15 opening. Before: "the five phases". After: "the six phases".
- Architecture §7.3. Before: "at start-up, items that no connection, search setting, MCP server or unfinished task refers to are deleted". After: "items that this data folder once referred to and that no connection, … refers to now are deleted … An item that another data folder of the same channel refers to is never deleted this way (requirements §10.8)."

Notes:

- **§10.11.3 item 1 holds in Settings since X04** (round 4): the picker for search by meaning offers only embedding models on a Chat Completions or Responses connection, and the model form does not enable the embedding kind on Messages. A stored choice on Messages is shown marked, not rewritten. Settings can still leave one there another way: see "Open choices".
- **"↻" hides when zoomed out**, as built; the owner kept it.
- **Two design lines follow this text** (`4fa7a87`): `session-network.md` §4.2 and `ask-anywhere.md` "The setting".
- The subject of `4eb10eb` does not say it waited; its body and the v0.70 history entry did, and `ec15abe` marks the entry agreed.

## Round 4: agreed by the owner, 2026-12-11

Built for the owner's answers given after round 3 (plan-4.md, fixes-4.md). Every commit says "agreed by the owner, 2026-12-11 (<item>)".

### U05, the open part of question 13: the name of a conversation whose summary stays home (v0.76 `792f548`, v0.79 `ad2168d`)

- §10.7, structure-only share. New, after "A conversation with a summary carries the name the Mindweave page shows for it.": "A summary written with branches is left out while one of those branches that still exists is unticked (v0.60). The conversation then carries its own title, or “未命名会话” (Untitled conversation), in a share with content and in a structure-only share alike, because the summary's name was written from those branches too (v0.76)."
- v0.79 only reworded v0.76's sentence: it said the summary is left out when its branches "are not all ticked", which dropped "that still exists". No rule changed. `sharing.md` S6 and §6.6 points 1 and 2 say the same.

### Question 28: long approval arguments are cut on the card and copied whole (v0.77 `08c7785`, wording `63430a6`)

- §10.4.6 "Calls with side effects" item 3. New, after "… and offers “允许” (Allow) and “拒绝” (Deny).": "Past 4,000 characters the card shows the start of the arguments, never half a character, with a note that says they are cut there and how long they are; “复制参数” (Copy arguments), on every third-party card, copies the whole formatted arguments, every key and value the server gets (v0.77)."
- Architecture §15.7. Before: "The approval card shows the server, the tool and the arguments (long arguments are cut at 4,000 characters and can be scrolled); …". After: "… (long arguments can be scrolled; past 4,000 characters the card shows their start, never half a character, with a note that they are cut and how long they are, and “复制参数” (Copy arguments) copies them whole; the whole text is kept with the card, in memory only); …".
- `63430a6` added "never half a character" and "every key and value the server gets" to both, as v0.77's history entry and `mcp.md` M16 already said; no new version.

### Question 24 (b): v0.70 marked agreed (`ec15abe`)

- v0.70's history entry. Before: "(for the owner's yes, question 24 b)". After: "(agreed by the owner, 2026-12-11, question 24 b)". No rule changed; the four architecture sentences carry no mark in the text, and the commit message says they are agreed.

### W09: acceptance rows for §10.6 (v0.78 `d321731`, v0.80 `0f3674a`)

- Chapter 11. New heading, after the interface language's table: "Smaller additions acceptance (v0.27, §10.6; not part of the first-release bar):". New rows, all checked against the code:

| Scenario | Observable expected result |
| --- | --- |
| Ask, open another conversation of the same workspace, and type in its input box while the answer finishes | The first conversation has a new-answer dot in the sidebar; a notice names it; the typed text goes on into the input box, and pressing the notice's × leaves the focus there |
| Click that notice | The conversation opens, and the notice goes |
| Ask, then switch to another workspace before the answer finishes | The workspace picker marks the first workspace; a notice names it, and clicking it switches there, opening the conversation when it is the only one with a new answer |
| Turn off “当前工作区内也弹出提示” (Also notify in the current workspace) in Settings › Notifications and suggestions, then let an answer finish in a conversation not on screen | No notice appears; the sidebar still marks the conversation; answers in other workspaces still bring notices |
| Turn on “新回答提示音” (Play a sound for new answers), then let an answer finish out of sight | The system's alert sound plays as its notice appears; with the setting off, the default, no sound plays |
| Open Settings › Usage statistics and switch between “全部工作区” (All workspaces) and “当前工作区” (Current workspace), and between “按日” (By day) and “按月” (By month) | The figures count every workspace, then only the current one. Tokens, requests and tool calls cover the last 30 days or the last 12 months; tokens and requests are also given by model and by purpose. The activity counts are plain counts of what the scope holds, whatever the period, and its active days are counted over all time and over the last 30 days; the usage calendar shows the last year either way. Nothing rates learning |
| A service returns no usage for a request | That request is counted apart, as one with no usage returned; no tokens are estimated for it |
| Enter input and output prices for a model | An approximate cost appears for that model and in the total, marked as an estimate; a model without prices shows no cost |
| Restore a backup from Settings › Data and storage › Backups while an answer is being written | The app asks before stopping it; drafts are saved; every workspace goes back to the backup's moment; a “恢复前” (Before restore) backup of the data from before is in the list |
| Restore that “恢复前” (Before restore) backup | The data from before the first restore is back |
| Delete a backup from the list | One confirmation says what is freed and that it cannot be undone; the backup leaves the list |
| Rename a workspace and press “建议名称” (Suggest names) | Up to three names are offered, made from its conversations' titles (an untitled one by the start of its first question), its summaries' names and its current name; none is the current name. The first is shown after the text in the box: Tab fills it in, and Tab again gives the next; “更多建议” (More suggestions) shows them all. Nothing is renamed until the user picks one and saves it |
| With “自动准备工作区名称建议” (Prepare workspace name suggestions automatically) on, the default, let three conversations get titles, wait, then rename the workspace | Names are shown at once, without a request |
| While names are being prepared in the background, ask in two conversations | Both answers start at once; the names wait |
| Turn “自动准备工作区名称建议” (Prepare workspace name suggestions automatically) off | No names are prepared in the background; “建议名称” (Suggest names) still works |
| In Settings › Appearance choose “浅色” (Light), then “深色” (Dark), then “跟随系统” (Follow system) | The window changes at once each time, without a restart; following the system, the default, it changes when the system's mode does |
| Right-click a conversation in the sidebar, with none selected and “选择” (Select) off | A menu of its actions opens, “打开” (Open) first; each acts on that conversation, whether or not it is the open one |
| Double-click a conversation in the sidebar | The first click opens it; then its title becomes an edit box with the text selected, as “改名” (Rename) in its menu does; Enter or leaving the box saves, Esc cancels |
| Select conversations, or turn on “选择” (Select), then right-click or double-click one | No menu opens and no rename starts |

- v0.80 corrected four of v0.78's rows before they were shown to you. Sound row, before: "let two answers finish out of sight together | One sound plays"; after, as above. Statistics row, before: "The figures count every workspace, then only the current one, over the last 30 days or the last 12 months; … activity and tool calls are plain counts"; after, as above. Names row, before: "Two or three names are offered"; after: "Up to three", and how they are shown. Right-click: the row now names the selection exception, merged into the last row.

### V05 (B) (iii): a request sent again only for room gives way to the user (`2e389c9`)

- Architecture §6. Before: "… while a user request is waiting, no new recommendation or suggestion task starts, and ones already running are not interrupted." After, new sentences after it: "One request is the exception, for titles, names and recaps too. When a reasoning model on a server on this computer spends a request's whole output limit on reasoning, the app's own request is sent again with more room. That second request gives way to the user: user work for that server cancels it once queued, and it is not sent while such work runs or waits. The task then ends with the first request's reason (reasoning-and-status.md §1)."

### V15: the cache of a Claude run's last request (`dc54da1`, `a63d403`)

- D-049, "R8 stays". New at its end: "(Closed in D-052, 2026-12-11: the messages miss the cache, and the miss is accepted.)"
- D-052, "R8 changes on the Messages protocol only". Before: "Because the tools stay at the start of the request, the cache the run's earlier requests built holds; this settles the cache point D-049 left to prompt caching step 3." After: "Because the tools stay at the start of the request, the tools and system text the run's earlier requests cached are read from the cache when they are the tools the request before offered and that start is long enough to cache (a provider's least cacheable start; the instructions alone are shorter). The conversation and the run's results are not: the service drops the messages cache when `tool_choice` changes (corrected 2026-12-11, below)."
- D-052. New dated item: "2026-12-11, agreed by the owner (V15 …): the last request's messages miss the cache, and the miss is accepted. Anthropic's prompt caching documentation (read 2026-12-11) says a change of `tool_choice` drops the messages cache and keeps the tools and system caches. The last request of a Claude run turns `auto` into `none`, so it sends the conversation and the run's results uncached; this entry first said the run's cache held. Such a request marks only the instructions for the cache, not the messages: a mark there would write them again at the writing price (about twice the input price for the default hour, 1.25 times for five minutes), and only a further request with `none`, after a reply with no answer, would read them. Keeping `tool_choice: auto` on that request, with the instruction alone, would keep the cache but offer tools, against requirements §10.4.4, how a run proceeds, item 3. So R8 stays and the miss is accepted: one uncached request in a run that reaches a limit, or after every tool was withdrawn. This closes the cache point D-049 left to prompt caching step 3. Not checked on a real call."
- `runs-and-tools.md` R8's reason says the same. The sentence on cache marks follows a code change made after review (`17e391e`): the request marks only the instructions, so the miss costs what an uncached request costs, as the choice was described to you.

## Round 5: agreed by the owner, 2026-12-12

Round 4's open choices, each with the owner's answer of 2026-12-12 and what changed for it (README, Round 5; fixes-5.md). Only X03 changes the requirements; its commit says "agreed by the owner, 2026-12-12 (X03)". The others change UI text or a design note, or nothing.

### X03, the 取网页 (fetch_page) card: (a) (v0.81 `660752c`)

- §10.4.5 "URLs that need approval (Q10)". New, after "It shows the full URL and offers “允许” (Allow) and “拒绝” (Deny).": "An address longer than 4,000 characters, counted as it is sent (a character outside ASCII counts as its encoding), is never read and gets no card: the model gets the reason as the call's result and continues, and the step's title shows the address's first 4,000 characters (v0.81)."
- Design only: `web-search.md` W17 says how (the address without its fragment, which is never sent; after review, `246cbc5`, the length as written no longer counts), and that a step title longer than 4,100 characters is cut where it is shown, for titles stored before the rule.
- The limit applies to every fetch_page address, also one read freely, as the sentence says; the v0.81 entry speaks of the card. This is set out in README, Round 5, "For the owner"; kept unless you say otherwise.

### X01, the "Not in it" line: (c) both

- No requirement change: the §10.7 sentence "With content, it also names each conversation whose summary is left out." stands; the line never leaves the app.
- UI text. Before: the conversation's name as it leaves, e.g. “未命名会话”. After: that name, then the summary's short name in brackets: “未命名会话（火车全程）”, "Untitled conversation (Whole line)"; one name when the two are the same (Mac Claude's choice).
- Design only: `sharing.md` S6 (the Summary row) and S7 say so (`39f4971`).

### X01, a share of structure only: keep

- No change. v0.76's sentence of §10.7 stands: the conversation "carries its own title, or “未命名会话” (Untitled conversation), in a share with content and in a structure-only share alike".

### X03, "exact": (a) keep

- No change. §10.4.6 item 3 (v0.77) stands: “复制参数” (Copy arguments) "copies the whole formatted arguments, every key and value the server gets".

### X04, an embedding model left on a Messages connection: (a)

- No requirement change: §10.11.3 item 1 already says an embedding model is on a connection "that speaks Chat Completions or Responses; the Messages protocol has no embeddings".
- Design only: `ask-anywhere.md` "The setting" (`a82f8a3`). New, after "… (the kind is not enabled, and its tooltip says why).": "From the other side, the protocol picker does not enable Messages while the connection holds an embedding model, since its models share the protocol; the tooltip says why, and a preset whose protocol is Messages fills only its address there. A connection with chat models only is not affected." Before: "(its connection's protocol changed after it was chosen, or an older version stored it)". After: "(an older version could store one)".

### X06, what gives way: keep

- No change. Architecture §6 as round 4 wrote it (`2e389c9`) stands: "user work for that server cancels it once queued, and it is not sent while such work runs or waits".

### X11, two tooltips: "up to three"

- No requirement change (v0.80 already says up to three). UI text, both languages. Before: "The model offers 2–3 names to choose from." / “由模型给出 2–3 个名称供选择”. After: "The model offers up to three names to choose from." / “由模型给出最多 3 个名称供选择”; “换一批” (Suggest others) the same.

### To know, nothing to choose

- X09, X12 and X05 stand as round 4 reported them.

## Open choices

None is open. Every choice listed before has an answer, above. Round 5's review raised two points past the answers, the reach of fetch_page's limit (Y02) and the Anthropic preset on a connection with an embedding model (Y03); neither changes the requirements, the architecture or the decisions as built, and both are in README, Round 5, "For the owner".
