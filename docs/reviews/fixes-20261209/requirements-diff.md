# For the owner: what this branch changes in the requirements, the architecture and the decisions

Branch `task/fix-findings`, every change since `def1c0e` (rounds 1 to 3) to `docs/requirements.md` (v0.59 to v0.75), `docs/architecture.md` and `docs/design/decisions.md`. Grouped by question of the list of 2026-12-09. Each change is given as the sentence before and after; a new sentence has no "before". The revision history (§14) gains one entry per version and is not repeated here.

**Agreed** means the owner answered: questions 16, 20, 22 to 28 and 55 on 2026-12-11; 13, 18 (b, narrowed) and 34 on 2026-12-10 ("Keep them all"); 7 (a), for health finding P2-3, on 2026-12-10. **Waits for your yes** is only question 24 (b), the last group. Proposal v0.61 (question 16 (a)) was reverted and is not here.

## Agreed

### Question 13: a share leaves out a summary written with an unticked branch (v0.60, `36d8bab`)

- §10.7, the "Summary" row of what a share holds. Before: "The current version; history versions and candidates are left out". After: adds "A version written with branches (§10.10.6) is left out while any of those branches that still exists is unticked; the conversation then has the mark that one exists, as without content."
- §10.7, what a share keeps. Before: "a summary link between two shared conversations, with its note only when content is included." After: "… only when content is included and both summaries are in the share."
- §10.7, the dialog. New: "With content, it also names each conversation whose summary is left out."
- Note: its history entry still says "(proposal)", written before your answer.

### Question 16 (b): a picture keeps the window in front, and the box can clear it (v0.63, `7343687`)

- §10.11.1 "Quoting from outside" item 4. New, after "Both are shown under the quote and sent with it.": "For a picture they are the application and window in front when the shortcut was pressed, which the rectangle need not cover: the box shows them, and the user can clear them before keeping. A picture cleared so, or taken with no application in front, is kept as from the screen, and a pasted screenshot as from the clipboard. Such a picture is shown, sent and shared as a screen picture, with no application."

### Question 18 (b, narrowed): a reply the time limit cuts after more than a short line is the answer, stopped (v0.62, `92fb5b9`)

- §10.4.4 item 3. New: "When the time limit is reached while the model is still writing a reply before the last one, and that reply has more than a short line of text (about 100 tokens), the text is the start of the answer: the answer ends as “已停止” (Stopped) with the reason stated, and no last request is sent … A reply with a short line or less goes to the last request as above: the line may be one written before a tool call, … and it stays in the answer."
- Architecture §15.5 item 4. New: the same rule, pointing to `agent-loop.md` §1.2.
- Note: its history entry still says "(proposal)", written before your answer.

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

W03 is blocked (an approval card with every argument freezes on one long run); the documents still say 4,000 characters. See "Open choices" below.

### Question 55 (a): the output limit's note mentions reasoning (v0.73, `e8369f2`)

- §9.6. Before: "The setting says in one line what it does and when to change it (raise it when answers are often cut off; lower it for shorter answers or lower cost), and an info icon beside it explains the details on hover." After: "An info icon beside the setting explains it on hover: what it does, and that a reasoning model's thinking usually counts toward the limit too, so a limit set too low may leave the model no room to answer. When the limit leaves an answer empty, the failure says to raise it."
- Decisions D-029. New: "Since the copy audit of 2026-12-06 the short explanation is gone: the icon's tooltip says it all, including that a reasoning model's thinking usually counts toward the limit."

### Question 7 (a), health finding P2-3: what a writer may add within one format version (`9c615ad`)

- Architecture §16.2. Before: "A reader refuses a higher major format version; within one major version only optional fields are added." After: "A reader refuses a higher major format version. Within one format version, a writer may add optional fields, block kinds and stored names; a reader that meets a block kind or stored name it does not know refuses the file as made by a newer Mindweave. A change an older reader would read wrongly, such as a field whose meaning changes or that goes, raises the version."

### Question 34 (a): CI checks the performance classes only (`311221c`)

- Decisions D-051. New item: "the hosted CI runners change hardware from run to run, so no baseline is recorded for them. CI checks the classes only, and the 25% comparison runs on the development Mac."
- Note: the item still says "proposed and not yet answered", written before your answer, and it went in with code (U38's follow-up), not in a commit of its own.

## Waits for your yes: question 24 (b) (v0.70, `4eb10eb` and `b727039`)

Seven requirement sentences and four architecture sentences take what is built. Nothing in the code changes with them.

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

To know before you answer:

- **§10.11.3 item 1 is not enforced yet.** Settings still offer an embedding model on a Messages connection; only the request fails when it is used. A small code follow-up is not built: offer only models on a Chat Completions or Responses connection in the picker. Recommended, if you take the sentence.
- **"↻" hides when zoomed out.** That is how the network draws it now; if you want it always visible, the sentence and the code change together.
- **Two design lines already follow this text** (`4fa7a87`): `session-network.md` §4.2 ("↻" after the label) and `ask-anywhere.md` "The setting" (the protocol sentence, outside the five agreed design passages). A "no" changes them too.
- The subject of `4eb10eb` does not say it waits; its body and the v0.70 history entry do.

## Open choices

None of these is built beyond what its row says. Round 3's are in [README.md](README.md), "Round 3"; round 2's in fixes-2.md; round 1's in fixes.md.

### From round 3

- **W03, the approval card (question 28).** Showing every argument freezes the window on one long unbroken run, such as a file sent as base64. Options: (a) give long runs break points for display only, and copy the arguments without them; (b) a text view that lays out only what is on screen; (c) refuse approval past a size. Recommended: (a), which keeps your answer and is the smallest change.
- **W06, search by meaning's threshold (question 54).** No ratio to the top hit keeps every relevant hit and also trims a question about nothing: that needs at most 0.67 and more than 0.91 at once. A fixed score fails too. Options: (a) a ratio near 0.67, which only trims the tail of real questions; (b) 0.92, which empties questions about nothing but drops 7 of 26 relevant hits; (c) keep 8 hits. Recommended: (c) for now; the answer treats the hits as material and can ignore weak ones.
- **W09, §10.6 has no acceptance.** Answer 25 did not cover it. Options: write rows for §10.6, or leave it. No recommendation.
- **W01, a picture shared with its window.** It travels as text from that application, so the reader sees a text quote, not a picture. Making it a picture changes the shared file's format. Also the box's hint, "The rectangle may not be over this window.", could read "the window named above". Recommended: the wording change; leave the format until sharing changes for another reason.
- **W02's trade-offs.** A tool whose allowed values do not fit the 1,000 characters is offered without the list (the server still checks), and examples no longer reach the model. Recommended: keep.
- **The "proposal" marks.** v0.60 and v0.62 and D-051's item still say proposal or not yet answered, though you kept them on 2026-12-10. Recommended: one documents commit that marks them agreed.

### From round 2

- **V04, removing a key when the key store is locked.** It now says "Key removed." and leaves the item for the next cleanup. Options: (a) keep, and propose that a removal does not prompt (architecture §7.3); (b) keep the order and say when the key store did not delete the key; (c) undo part of the change. Recommended: (b).
- **V05 (A), who gets a retry with more room.** A reasoning model cut off on a title is asked once more with more room, also on paid remote services. Options: (i) only servers on this computer; (ii) every service, hidden reasoning included; (iii) as now. Recommended: (i), so no paid request is added unstated.
- **V05 (B), the wait.** On LM Studio and Ollama the next answer can wait 40 to 109 s behind a title's retry. Options: (i) keep; (ii) a retry asks for at most four times the first; (iii) a waiting question cancels a retry sent only for room. Recommended: (iii); your question comes first.
- **V05 (b), asking a local server not to reason.** llama.cpp obeys it; LM Studio and Ollama ignore it harmlessly. Keep or drop. Recommended: keep.
- **V06, a sentence parted by a page break in a PDF.** Joining across pages needs page headers, footers and numbers recognized first. Recommended: leave it, as a unit of its own later.
- **V07, continuations made by older builds.** They do not carry their parent's quote. Options: (a) a migration, tried first on a copy; (b) leave them. Recommended: (b), unless a trial shows your data has such continuations.
- **V11, titles of emoji only.** A fetched page titled only with emoji (or `Ⅻ`, `①`) now shows its host. Keeping them needs a rule for which symbols count. Recommended: leave it.
- **V13, the first search after a start.** It still takes about 165 to 210 ms on 1,000 summaries. Options: record it as a known case, or fill the cache when a workspace opens. Recommended: record it.
- **V14, the 220 roots speed case.** Its baseline still allows the old speed. Recommended: record it again at a quiet `scripts/perf.sh record`.
- **V15, the cache of a Claude run's last request.** Changing `tool_choice` drops the cache, so that request is sent uncached; D-052 and `runs-and-tools.md` R8 claim more. Options: accept the miss and correct both; or keep `tool_choice: auto` on Messages, which changes §10.4.4 item 3. Recommended: accept and correct. Not checked on a real call.
- **V01's date.** The format agreement (question 7 (a)) is dated 2026-12-10, as your answer list records it; the round's task said 2026-12-09. Recommended: keep 2026-12-10.

### From round 1's review

- **U03, a recap that covers a question it never read.** After a join it is kept and shown as older. Options: keep, or drop it. Recommended: keep.
- **U07, environment values in a third-party tool's results.** Every value of 8 or more characters is removed, secret or not, so a path or a region reaches the model as `[redacted]`. Options: keep, or mark each variable secret or not (changes M3 and §10.4.6). Recommended: keep until a real server needs such a value.
- **U15, the longest link a flowchart may draw.** It is 5; 3, the range Mermaid documents, brings the worst case from about 0.6 to 0.9 s down to 0.35 to 0.55 s. Recommended: 3.
- **U17, the rounds line.** The request after every tool was withdrawn still tells the model how many tool rounds are left, though it offers none. Recommended: drop the line there.
- **U29, telling the model a quote was cut.** Options: a mark stored with the quote (changes what is stored), or a line written into the quote's text, which the user sees too. No firm recommendation; the line needs no stored change.
- **U05, the name of a conversation whose summary stays home (the open part of question 13).** The name still comes from that summary, so it can describe the unticked branch. Recommended: use the conversation's own title, or "Untitled conversation", while the summary stays home.
- U30's choice (Send with no model) is settled by question 22 (a).
