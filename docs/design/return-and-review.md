# Return and review

**Status:** approved by the owner on 2026-11-26 (D-044), after the discussion of 2026-11-25: the decisions R1 to R9, the writer's calls, the failure cases, the acceptance scenarios and the order of the increments. Increments 1 to 3 are built (0.7.7, 0.7.9, 0.7.13), and R2 by actions (0.7.20) with its filter and “写回顾” (0.7.21, 0.7.22); increments 4 and 5 are not. The requirement and architecture text (requirements v0.33 §10.10; the glossary, entity rows and §11 of the architecture) was confirmed by the owner on 2026-11-26, with the Chinese wording “回顾” (recap), “未解决的问题” (question left open), “自动写回顾” (the Settings switch) and “延伸” (Extend). Written as a draft in `docs/ideas`; "this draft" below means this note.

**Related:** [more directions](../ideas/more-directions.md) (direction 6, gentle return), [evolution.md](../evolution.md) D8 ("Relation to other directions from the same discussion"), [session-network.md](session-network.md), [requirements](../requirements.md) §4.2, §6.3–6.5, §7, §10.1–10.3.

## Settled before this draft

- Answers are cheap; the questions and the path are what is worth keeping (owner, session-network.md §1).
- Branching is the valued core. The summary network's value lies in accomplishment, curiosity and sharing (owner, 2026-11-19).
- No review schedule to manage, and no assessing of learning results (requirements §5.4). No reading state infers understanding (§7.1).
- One general mechanism, not a view or a feature per scenario (evolution D8).
- The network's look, exploration places and `node_layout` are settled (D-035, D-038) and are not reopened here.
- The owner rarely clicks "summarize" (session-network.md §1). Anything that appears only after a manual step stays mostly empty.

## What exists today (code at 0.6.11, checked 2026-11-25)

| Topic | Today |
| --- | --- |
| Coming back | At start the last workspace's last page is restored, and each conversation's reading position and draft. Nothing says what happened before or where an exploration stopped. No "last visited" time is stored beyond `updated_at` columns. |
| New answers | A dot in the sidebar and on the workspace picker for an answer that finished while its conversation was not on screen (D-024). Not shown in the summary network. |
| Returning from a branch | “返回来源” (Back to source) opens the parent at the selected passage and highlights it. No text from the branch comes back. The parent's answers list their branches as quote chips. |
| Unresolved questions | No such concept in code. The summary prompt asks the model to keep "the questions still open" inside a summary's text. |
| Summaries | One conversation each. Generating again covers the whole conversation and gives a candidate version; nothing extends an existing text. |
| The user's summaries in answers | Only through the `search_summaries` tool: a keyword score over current versions, when tools are on and the workspace has summaries. |
| Recommendations | Up to 3 recommended questions in new exploration and 1–3 recommended nodes in the summary network, each needing a basis summary. |
| Summary links | Made by the user, or suggested by the model on request and confirmed. Same workspace only. |
| Across workspaces | Nothing: no links, no search, no categories. Only the new-answer marks cross workspaces. |
| Later content | A summary whose conversation has grown shows “有后续” (later content) in the network's details. |

## Boundary with reply quality (proposal, the owner settles it)

The reply-quality discussion owns everything inside an answer or a summary: the answer prompt, follow-up suggestions, memory, the summary prompt. This draft owns what is kept and shown between sessions of use. Two places touch:

- **A mark set at the end of an answer.** Proposed: reply quality decides whether an answer carries anything extra and in what form; this draft decides what is stored from it, and where it shows later.
- **Answers that build on the user's own summaries.** Proposed: which summaries are relevant and how they are found is here (it is the same question as review); how the answer prompt uses them is reply quality's.

## Questions, in the order they depend on each other

1. What is kept for each conversation so that it can be brought back: decided, R1.
2. When it is written, and what it costs: decided, R2.
3. What returning from a branch shows: decided, R3.
4. What coming back after some days shows, and where: decided, R4.
5. Unresolved questions as the edge of an exploration in the summary network: decided, R5.
6. Answers that cite the user's own summaries (with reply quality): decided, R6.
7. Extending a single summary on request (§10.2): decided, R7.
8. Joint summaries of several conversations (§10.1): decided, R8.
9. Relations across workspaces and automatic categorization (§10.2): decided, R9 (nothing).

## Decisions

**The word (writer's call, 2026-11-25).** The short text of R1 is called a **recap** in this draft. It was "note" in the discussion until R5; the reply-quality draft uses "note" for a text the user writes in Settings, and one word must not mean both. The glossary row and the Chinese wording come with the requirements text, and the Chinese wording is the owner's.

### R1 What is kept for each conversation (2026-11-25)

- Each conversation gets a short recap, written by the model with no action from the user, like the automatic title.
- The recap has two parts: one or two key points, and at most two questions left open.
- The same recap is what shows in every place of return: at the branch entry in the parent, in the summary network's details for the conversation's dot, and on coming back after some days. No place gets material of its own.
- Facts the app already has (where reading stopped, branches never opened, failed answers, later content after a summary) may show beside the recap; they need no model.
- The recap is not a summary node: it has no versions, no read state and no ring, and the user does not manage it.

Considered: structure only, with no model (free, but no key points come back from a branch); a mark set by the model at the end of each answer (no extra request, but it piles up per answer and lies inside the answer, which is reply quality's).

Follows from it: a new table (a migration, tried on a copy of the owner's data first), and a glossary row for the recap before any code.

What the recap says, after the owner's trial of 2026-12-04 (recaps "can't even express itself clearly"; the open questions "have actually already been answered"):

- **Key points** state what was learned about the subject, in words a reader understands without the conversation. They do not describe what the answer did.
- **A question left open** is only one the user asked that the answers did not reach. Something already covered, even briefly, does not count; nor does asking to repeat, simplify, expand or continue, nor a new topic (that is what recommendations are for). When unsure, there is none.
- **Strict, by the owner's choice** (2026-12-04, after a check with the same model on the five conversations of the trial: the first way offered 6 open questions, at least 5 already answered; the current way offered none). Few dots will carry the mark; that is accepted.
- **The model sees each answer whole in outline.** A message over 5,000 characters keeps its opening, the headings of the part left out, and its end, with a mark that the message is complete. Cut at its opening alone, a long answer read as one that stopped, and the model asked for the rest. All messages together are at most 16,000 characters, the newest kept. On the owner's data (60 conversations with more than one question) the model now sees the end of every answer sent (91% before) and every heading (84% before); a request is about a quarter larger.

### R2 When a recap is written (owner, 2026-11-25)

The owner's rule: a recap is not written each time a conversation is left. It is written only for a conversation that has rested for a fairly long time and that matters more than most; a conversation with no new messages never gets a second recap.

- **Rest.** A conversation is due when 36 hours have passed since both its last answer finished and it was last read (the reading position's time). 36 hours is the default.
- **Weight** (replaced on 2026-12-05 by the actions below). It must be above the average weight of the conversations in its workspace. The weight is the one the summary network draws as dot size: the questions asked in the conversation and in its branches (requirements §7.3).
- **No new messages, no new recap.** A recap records the last message it covers. A conversation is due again only when it has later answers and has rested again.

The writer's details of the weight rule (the owner asked for them; change any):

- A conversation in which only one question was asked gets no recap, whatever its weight: its title and question already say what it is.
- In a workspace with fewer than 5 conversations the average says little; there a conversation needs 3 questions of its own, or a weight of 3.
- Archived conversations get no recap. A recap already written stays.
- The check is local and costs nothing: at start, and once an hour while the app runs. It writes at most 3 recaps per check and 10 per day, the most recently active first, so the first run over old data and a long absence stay cheap.
- The request gets the earlier recap and the messages after it, not the whole conversation again. It queues behind questions, titles and summaries (§9.2). A failed recap shows nothing and is tried at the next check.
- Settings has one switch for recaps, on by default, beside the automatic preparation of recommendations.

What follows: a recap exists only for older conversations that matter (heavier ones until 2026-12-05; since then, ones the user acted on). Right after leaving a branch there is no recap; the places of return must read well without one.

Considered: on leaving a conversation (the writer's first recommendation; a request per visit, most of them never read); after every answer; only when a place needs to show it.

From the owner's trial of 2026-12-04: it was hard to find which dot had a recap, and once found, it was not clear why that conversation was chosen. It was not an important one, and the owner had little memory of it.

**Changed 2026-12-05: by actions, with reasons** (the owner's answer through the decisions desk: "By actions, with reasons"; D-060, requirements v0.52 §10.10.1, §10.10.4 and §10.10.8). The weight against the workspace average goes. The rest, the limits, more than one question, not archived, and no new recap without new messages stay.

- **What counts.** Four actions of the user, each read from what is already stored; nothing new is recorded to count them:
  - *summarized*: the conversation has a summary node (it counts 2);
  - *branched*: each conversation whose branch source is in it, archived ones included (1 each);
  - *came back*: each question asked in it at least 12 hours after its previous message (1 each), read from message times; opening it without asking does not count, since only the last reading time is kept;
  - *quoted*: each question sent in another conversation that quotes a passage of it (1 each).
- **When it is enough.** A conversation is due when its count is 2 or more: a summary alone, or two of the others. Among due conversations the limits take the highest count first, then the most questions (the weight of §7.3), then the most recently active.
- **Checked on numbers first.** Before the rule is switched on, it is run on a copy of the owner's data, and the number of due conversations, with their counts, goes to the owner beside the number the weight rule chose. The threshold and the 12 hours are changed on those numbers, not on feel. On a copy of the owner's data of 2026-12-05 the rule chose 15 conversations where the weight rule chose 12, 9 of them due at once, and the two long unsummarized ones dropped out; the owner kept 12 hours and a count of 2 over the alternatives shown (due at 3; 6 or 24 hours) (owner, 2026-12-05: "12 h, due at 2").
- **No reason is kept or shown** (owner, 2026-12-05, after the pictures of a reason line under the key points: "Not good. Just leave this note out entirely."; requirements v0.53). The four counts are read at each check to choose and order conversations, and are not stored, so no migration is needed.
- **The filter** is a toggle in the canvas's bottom bar beside the legend ⓘ, “有回顾 (n)”, shown while any dot has a recap and the list is not showing (the owner's choice of 2026-12-05). While it is on, dots without a recap and their lines fade as they do outside a search; with a search too, a dot must match both. Nothing moves, and it is off each time the page opens.
- **Write a recap on request.** “写回顾” in a dot's details and in the conversation's menu in the list. It queues at the priority of a summary, is outside the limits per check and per day, and works with the Settings switch off. A conversation whose recap covers its last answer does not offer it, and the details say the recap is up to date. While it runs, the details show a busy line; a failure shows its reason with “重试” (retry), or the way to 设置 when no model or key can be used, through the shared helper of C3-6. In the list, the sidebar's notice says it is being written, then that it is written, up to date, or why not. The look passed (owner, 2026-12-05, "Passes", from pictures of the action offered, running and done in the details, the row menu and the sidebar's notice), and so did the busy line with its spinner and the failure line with 重试 or the way to 设置 (owner, 2026-12-05, "Passes").

Considered: keep the weight rule and only add the filter and a reason line (the reason would still be "many questions", which the trial found unconvincing); only on request (few recaps would ever exist, and the places of return would stay empty); write it when the user comes back to a rested conversation and show it there (a request per visit, the cost R2 first avoided).

### R3 Returning from a branch (2026-11-25)

- The immediate return stays as it is: the parent opens at the selected passage, highlighted, and nothing else is added.
- Once a branch has a recap (R2), its entry in the parent, the quote chip under the answer, carries the recap: the key points, then the questions left open. A branch without a recap shows its title, as now.
- The chip's look is the owner's to judge from a picture.

Considered: a "bring back" action in the branch that writes its recap at once (one request per click and one more control). Not taken now; it can be added later without changing what is stored.

### R4 Coming back after some days (2026-11-25)

- Nothing new opens. The app starts where the user was, as today, and no recap is shown at start.
- The new exploration page lists up to 3 questions left open, taken from the recaps, most recent first, above the recommended questions. Each names its conversation. A click opens that conversation with the question in the input box; nothing is sent.
- The summary network's details show a dot's recap.

Considered: a recap panel shown once at start after an absence (a surface for one scenario, standing before what the user came to ask); the summary network only (the page used least today).

The order and number on the page are a writer's call below.

### R5 Open questions in the summary network (2026-11-25)

- A conversation whose recap has open questions wears a mark on its dot. Changed 2026-12-04 (D-056): the user chooses the mark in the network's legend, a dashed ring (the default), a small open circle low beside the dot on the side away from its label, or none; the choice is kept. The dashed ring takes room round the dot as the summary ring does; the small circle takes none.
- There is one ring per dot, however many questions it has. The questions are listed in the details; a click on one opens the conversation with the question in the input box, and nothing is sent.
- The details say in words that the conversation has open questions, so the ring is never the only sign (requirements §7.3). The legend gets one line.
- The ring must stay easy to tell from the two marks near it: the solid summary ring, which the same dot may also wear, and a recommended node, which is a light dashed dot with a “推荐” (Recommended) label. The owner judges this from a picture of the canvas with real data, in both themes.
- The owner's answers of 2026-12-04, through the decisions desk:
  - The dashed ring alone did not pass: with the summary ring and a selection ring, a dot wore too many rings. Selection on the network became a glow, everywhere ("Passes"); a search hit keeps its ring. The mark became the user's choice (D-056).
  - “不感兴趣” (Not interested) sits on its own line under each question in the details.
  - The recaps migration (v25) reaches the owner's data only once their own `scripts/daily.sh trial task/recaps` opens the copy cleanly.
  - The choice in the legend (three buttons, 虚线圈 / 小空心点 / 不显示, under the line for questions left open): "Passes", judged from pictures of the picker and of the small circle, light theme. Requirements v0.46 and D-056: "Confirm".

How an open question ends (writer's call, no objection from the owner):

- the user asks it: it is removed, like a used recommendation;
- the user marks it “不感兴趣” (not interested): it is removed and remembered;
- the conversation gets a newer recap: that recap's questions replace the old ones.

A question typed by hand in its conversation, rather than sent from the list, ends none of these ways, and a recap is not always replaced. So while the conversation has a complete answer that stands newer than its recap (the recap is older, as the details already say), its questions stay listed, each with the note “之后可能已经回答过” (may have been answered since): on the new exploration page, on the branch entry (R3) and in the network's details. Nothing guesses which was answered, and the dot keeps its mark, since the questions are still open (owner, 2026-12-11, question 20 (b); requirements v0.66 §10.10.3). "Older" is the store's own test, the one behind the details' line, read with each open question.

Considered: a short open line leaving the dot (the owner: it would look ugly); a soft halo behind the dot (the writer's recommendation; no shape reused); each open question as a light dot of its own (more dots, room in the layout, and too close to recommended nodes); details only (the edge is invisible until a click).

### R6 Answers that build on the user's own material (2026-11-25)

The reply-quality draft decided (its Q4, owner, 2026-11-25) that before each answer one local keyword search of the workspace's summaries runs, and the top three matching titles go into the answer prompt with "build on these; do not explain them again".

- That search also covers recaps: their key points are searched with the summaries, under the same limit of three. A match on a recap sends its conversation's title and its key points.
- The boundary: this draft says what material exists and can be found; reply quality says how the answer prompt uses it. The reply-quality decision gets one added line when the two branches merge.
- Accepted cost: more material means more chance of a wrong match, which can make the model skip an explanation the user needed; a recap is written by the model and never confirmed by the user.
- Writer's calls (2026-12-05, increment 3):
  - A conversation that has a summary is searched by its summary only, not also by its recap: the summary is the user's own, and one conversation does not take two of the three places.
  - A recap is searched as its conversation's title, with its key points as the body, by the same rules and ranking as a summary. Its questions left open are not searched.
  - The prompt lists the matching recaps after the summary titles, each title with its key points under it, and says they were written by the app, are not checked by the user, and may be incomplete, so the model still explains where the question needs it.
  - As with summaries, the recaps of archived conversations are searched too.

Considered: summaries only, as decided there (little is found where the user rarely summarizes).

### R7 Extending on request (2026-11-25)

- The details of a selected dot that has a summary or a recap offer one action, “延伸” (Extend). One request returns up to 3 recommended nodes beside that dot.
- They are today's recommended nodes in every respect: the same drawing, “开始探索” (Start exploring) and “忽略” (Ignore), never saved into the layout, no recommendations derived from them (requirements §10.3.2).
- A recommendation's basis becomes a summary or a conversation with a recap. This is a storage change (a migration) and a change to §10.3.2.
- The automatic summary link “来自推荐” after the first summary (§10.3.5) is made only when both ends have summaries; a start from a recap-based recommendation gets none.
- An open question continues inside its conversation; an extension starts a new exploration beside it. The two stay apart.
- It is built after recaps exist.

Considered: dots with a summary only, as §10.2 is written (usable only where the user summarized); no separate action (no way to ask for directions for one chosen dot).

### R8 A summary of a conversation with its branches (2026-11-25)

- “总结” (Summarize) gets a second scope: the conversation alone, as today, or the conversation with all its branches. On a root conversation this is a summary of the whole exploration.
- The result is the summary of that conversation's dot: the same summary node, ring, versions, candidates and read state. No new kind of node, and nothing new is drawn.
- A version records that it covers branches, and up to where in each. This is a migration.
- “有后续” (later content) then also reacts to finished answers that stand in any covered branch, and to a branch created after the summary.
- When the exploration does not fit the model's context, branches that have a summary or a recap go in as that text and the rest in full. The summary states which branches it took in shortened form.
- A summary with branches of an archived conversation follows the existing rule (D-021).
- Writer's calls (2026-12-06, increment 5):
  - **Which branches.** Every branch below the conversation at any depth that is not hidden by an archive. Each is fixed at its last finished message when the summary starts; a branch with no finished answer yet goes in as "no answer yet". While an answer in any of them is still being written, “连同分支” is refused until it finishes or is stopped.
  - **The request.** The conversation's own messages as for a summary of it alone, then one last message listing the branches in order (parent before child), each with its name, where it hangs and the whole passage it left from, then its questions and answers. The passage goes whole because the answer it is from may not be in the request: an attempt regenerated since, or a parent branch given as its short text. The messages are those the branch itself sends: each question with the latest attempt at answering it that has text, however it ended (D-051), never two attempts. Each message is written as the conversation's own are: a question with its quotes and notes, its attachments named with their digest or opening (§10.4.3), an answer with its sources list, and one that did not complete marked as cut off; a question of quotes or attachments alone is a question like any other. Nothing in this scope is read as context summaries: the conversation and its branches go in whole or as the short texts below.
  - **Shortening.** When it does not fit, branches go in as their short text one at a time, the one that saves most first, until it fits: a branch's own summary, or else its recap's key points, with its messages after what that text covers. The model is asked to name, at the end, the branches it read in short form. If it still does not fit, “总结” is refused, saying how many branches have neither a summary nor a recap.
  - **The look.** On a conversation with a branch that is not archived, “总结” opens a menu: “只总结这个会话” and “连同全部分支一起总结”. Without such a branch it summarizes at once, as before. The sidebar row menu adds “连同分支一起总结” on a row with branches. A version's coverage line adds “含 N 个分支”, with how many were read in short form and how many have since been deleted.
  - **Later content.** “有后续” on such a version: any finished message that stands in a covered branch after its fixed range (a question taken back and its attempts do not, requirements §7.1), and any visible branch created under the conversation or a covered branch after the summary. The note under the title says the newer content may be in a branch.
  - **Kept and carried.** A deleted branch stays named in the coverage as deleted. An edit of a version keeps its coverage. A device backup carries the coverage; a shared page does not, so a received summary covers its conversation alone.

Considered: any selection of conversations (a summary that belongs to no dot needs a new kind of node and a place in the settled picture); no joint summary.

### R9 Across workspaces and categorization: nothing (owner, 2026-11-25)

- No relations across workspaces and no automatic categorization are designed here. The owner: it is useless.
- Requirements §10.2 keeps them as vision; nothing in this draft prepares for them.

Considered: a "related elsewhere" list in the details, found by local keyword search (the writer's recommendation); stored summary links across workspaces.

## The approach in one piece

One new thing is stored, the recap, and everything else is an existing mechanism given more material.

| Piece | What it is | Model request | Storage |
| --- | --- | --- | --- |
| Recap (R1, R2) | Key points and open questions of a rested conversation the user acted on, or of one the user asked for | One small request per due conversation, capped per check and per day | New table (migration) |
| Branch entry (R3) | The recap on the quote chip in the parent | None | None |
| New exploration page (R4) | Up to 3 open questions above the recommended questions | None | Remembered "not interested" and asked questions |
| Dashed ring and details (R5) | The mark for open questions in the summary network | None | None |
| What the user already knows (R6) | Reply quality's local search also covers recaps | None | None |
| Extend (R7) | Recommended nodes for one chosen dot | One per click | A recommendation's basis may be a conversation (migration) |
| Summary with branches (R8) | A second scope of “总结” (Summarize) | One per summary, larger | A version's covered branches (migration) |

Writer's calls (agreed with the draft, 2026-11-26):

- **The new exploration page.** The open questions come first, then the recommended questions; each list keeps its limit of 3. The light placeholder in the input box stays the first recommended question, because Tab fills it into a new exploration, and an open question belongs to another conversation.
- **Sharing.** A recap is not part of a shared page. Whether a device copy carries recaps is the sharing design's to say; they can be written again on the other device.
- **What goes to the model for a recap.** The conversation's own messages and its earlier recap, as for a summary. The settings text that explains automatic requests names recaps (requirements §9.4).
- **Deleting.** A recap goes with its conversation or workspace. Archiving keeps it.
- **Language.** A recap is written in the language of its conversation, which is what the model reads; the interface language does not decide it (owner, 2026-12-04, D-055). A recap already written stays as it is.

## Out of scope

- A review schedule, reminders, notifications, streaks, or anything that grades or tests the user (requirements §5.4).
- A recap page or panel at start (R4), and any new view or main area.
- A "bring back" action that writes a recap at once (R3).
- A summary of an arbitrary selection of conversations, and merging summary nodes (R8).
- Relations across workspaces and automatic categorization (R9).
- Search by meaning. The searches here are the existing keyword kind.
- The look of the summary network beyond the one new ring, exploration places and `node_layout` (D-035, D-038).
- Everything inside an answer: follow-up suggestions, the answer prompt, the user's own Settings text (reply quality).

## Failure cases

| Case | What happens |
| --- | --- |
| No model connected, or the credential is invalid | No recap is written and nothing is shown about it; the places of return look as they do today |
| The recap request fails or returns something unusable | Nothing is saved; the conversation is tried again at a later check, within the daily cap |
| The model finds nothing left open | The recap has key points only; the dot gets no dashed ring |
| The conversation gets new answers after its recap | The recap stays, marked in the details as older than the conversation; its open questions stay listed in all three places with the note “之后可能已经回答过” (may have been answered since); a new one replaces it after the next rest |
| A conversation is opened while its recap is being written | The request finishes; the recap is saved only if the conversation still has no newer answer |
| Recaps are switched off in Settings | No new recap is written; existing ones stay and still show |
| A long absence, or the first run over old data | At most 3 recaps per check and 10 per day, the highest count of actions first; the rest follow on later days |
| A recap on request fails | The details say why, with “重试”; nothing is saved |
| A recap on request while the conversation has an answer running | The request waits behind it; the recap is saved only if no newer answer came meanwhile |
| The app quits while a recap is being written | Nothing partial is saved; the conversation is due again at the next start |
| An open question's conversation is archived or deleted | The question leaves the new exploration page; with deletion the recap goes too |
| Extend on a dot whose basis is then deleted | Its pending recommended nodes are removed, as today (§10.3.2) |
| A summary with branches does not fit the context | Branches go in as their summary or recap; if it still does not fit, the request is refused with the reason and no partial summary is saved (§6.4) |
| A covered branch is deleted after the summary | The summary keeps its text; its range notes that a covered branch no longer exists |

## Acceptance scenarios

1. **A rested conversation the user acted on gets a recap.** Given a workspace with ten conversations, one of them summarized and one with two branches, both with no activity for 36 hours, and one with eight questions and no action, when the check runs with a model connected, then the first two have recaps with one or two key points and at most two open questions, and the third has none. (Changed 2026-12-05, D-060.)
2. **No second recap without new messages.** Given a conversation with a recap, when days pass with no new answer, then no further request is made for it.
3. **A new recap after new answers and rest.** Given a recap and two later answers, when 36 hours pass without activity, then one request, containing the earlier recap and only the later messages, replaces the recap.
4. **The cap holds.** Given 200 old conversations that are all due, when the app runs for a day, then at most 10 recaps are written, the highest count of actions first.
5. **Returning to a parent days later.** Given a parent whose branch has a recap, when the parent is opened, then the branch's entry shows the key points and the open questions; a branch without a recap shows its title only. The immediate “返回来源” (Back to source) is unchanged.
6. **An open question becomes the next question.** Given open questions in two conversations, when new exploration is opened, then they are listed above the recommended questions, each naming its conversation; a click opens that conversation with the question in the input box and sends nothing; after it is sent, the question is gone from the list.
7. **Not interested.** When an open question is marked “不感兴趣” (not interested), it disappears from every place and does not come back with the same recap.
8. **The mark.** Given a conversation whose recap has open questions, then its dot wears the mark chosen in the legend in both views (by default the dashed ring), with or without a summary ring, the details list the questions in words whatever the mark, and the legend explains the mark and offers the choice. When the last open question is asked or dismissed, the mark goes.
9. **Answers build on recaps.** Given a recap whose key points match a new question in the same workspace, then the answer's prompt carries that conversation's title and key points among at most three matches (with reply quality's Q4).
10. **Extend.** Given a selected dot with a recap and no summary, when “延伸” (Extend) is clicked, then up to 3 recommended nodes appear beside it, each with a question and a reason, and “开始探索” (Start exploring) fills the question into new exploration.
11. **A summary with branches.** Given a root with three branches, when it is summarized with its branches, then the root's dot gets the summary and its ring, the summary states the covered range, and a new answer in any covered branch marks it “有后续” (later content).
12. **Nothing without a model.** With no model connected, every page looks and works as in 0.6.11.
13. **The filter.** Given a network where three dots have recaps, when “有回顾 (3)” is turned on, then the other dots fade, nothing moves, and turning it off brings them back.
14. **On request.** Given a conversation with one question and no recap, when “写回顾” is chosen in its menu, then it gets a recap, also with “自动写回顾” off; once its recap covers its last answer, the action is not offered.

## Increments (agreed 2026-11-26)

1. **Recaps, seen in the summary network.** The table, the rest-and-weight check, the request, the Settings switch, the recap in a dot's details, and the dashed ring (R1, R2, R5). The owner judges the ring from a picture and tries the migration on a copy of their data.
2. **Recaps in the two other places.** The branch entry (R3) and the open questions on the new exploration page (R4).
3. **Answers build on recaps (R6)**, after reply quality's search for matching summaries is built.
4. **Extend (R7).**
5. **A summary with branches (R8).** It depends on recaps only for explorations too large for the context.

Added 2026-12-05: **R2 by actions** (D-060), built in 0.7.x before increments 4 and 5: the rule checked on the owner's data, the filter and “写回顾”. The owner judges the filter and the action from pictures. The reason line was dropped after its pictures (owner, 2026-12-05; requirements v0.53).

Each increment is merged on its own. The requirements and architecture text is in requirements v0.33 (§10.10, with pointers in §4, §4.2, §6.3, §7.1, §10.2 and §10.3.2) and in the architecture's glossary, entity rows and §11.
