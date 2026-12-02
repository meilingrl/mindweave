# Mindweave design philosophy

Mindweave is a local desktop tool for everyday curiosity and personal study. It does not set out to build a grand knowledge system, manage projects, or turn casual reading into a structured curriculum. Its purpose is narrower and more practical: to make the small, recurring moments of asking follow-up questions with AI feel calm, continuous, and free of needless friction.

In daily use, what breaks concentration is rarely a missing grand feature. It is losing your place when a side question pulls you away, copying paragraphs of background into a new chat, wrestling with clutter when you only meant to explore a topic, or dealing with an interface that insists on managing what you read. Mindweave grows by refining those interactions until the software stays out of the way of thinking.

This document states the principles behind those choices. Product behavior follows the [requirements](requirements.md), and technical structure follows the [architecture](architecture.md); this document explains why they are shaped the way they are.

---

## 1. Follow the question, not a filing system

**No upfront tax on curiosity.** You open a workspace and ask. There are no folders to plan, no tags to maintain, and no graph to curate before or after a conversation. Organization stays optional and light so nothing stands between a passing question and a clear answer.

**Branch at the point of wonder, return without hunting.** Curiosity is rarely linear. Reading an answer often surfaces a term, formula, or claim that deserves its own detour. Creating a branch conversation from selected text pins an anchor to that passage and freezes the relevant ancestor context, so the child conversation opens already knowing where it came from. When the detour ends, returning to the branch source brings you back to that exact passage, while ordinary switching restores each conversation's own reading position and preserves unsent drafts. Keeping "where this branch began" separate from "where I last read" means neither disturbs the other.

**Pull outside context in without breaking flow.** When a question starts in another application or elsewhere on screen, quotes collect quietly with an optional note and wait until you are ready to ask. External material enters the main window clearly attributed—never disguised as words you wrote—so thinking stays centered in one place rather than scattered across temporary pop-up chats.

---

## 2. Keep the path, not just the answers

**Questions outlast answers.** When answers are easy to generate again, what makes an exploration worth keeping is the trail of inquiry itself: what you asked, how one question forked into another, and where an idea finally clicked.

**Every conversation has a place.** In the summary network, every conversation in a workspace appears as a dot, whether it has a summary or not. Summaries sit on top as an optional layer rather than the price of admission, and recaps appear quietly only after a conversation has rested and carried enough substance to warrant a look back.

**Truthful structure over synthetic tidy-ups.** Branch lines record real user actions and are never guessed by a model; topical summary links remain visually distinct from conversation lineage. In the spatial view, each exploration keeps a stable place so the workspace stays recognizable across visits instead of reshuffling whenever a message arrives; in the timeline view, the same explorations line up in the order they started. A dot's size shows only how much was asked—never mastery—and reading states make no claim about understanding.

---

## 3. A calm surface for reading and thinking

**Silence over coaching.** An exploration tool should neither nag nor steer. Mindweave omits follow-up suggestion chips under answers, quiz cards, guided modes, and start-up recap popups. System instructions ask for direct, well-structured explanations scaled to the question, while your own prompt always takes precedence.

**The page belongs to the reader.** Sending a question places it at the top of the viewport once; as the answer streams in, only the reader scrolls. Typography—generous line height, CJK-aware emphasis, muted bold colors, and adjustable text width—is tuned for comfortable reading rather than chat-feed density.

**Controls over prose.** Explanations stay brief unless an error, a privacy boundary, or an irreversible consequence calls for plain words. Common actions rely on clear icons, tooltips, and subtle status marks rather than walls of helper text.

**A few unified primitives.** Studying for a course, unpacking an unfamiliar subject on a trip, thinking through a personal question, or sharing a trail with an advisor are served by the same small set of mechanisms rather than separate modes or per-scenario views.

---

## 4. Honest boundaries and user ownership

**Local-first by design.** Workspaces, conversations, summaries, and attachments reside on your machine in a single local SQLite database. Credentials live in the operating system's key store and never enter the database or logs. With a local model server, nothing leaves your computer at all.

**No silent truncation, no silent switches.** When a conversation or attachment exceeds a model's context budget, Mindweave reduces older material explicitly through recorded digests and context summaries—or refuses with the reason—rather than quietly dropping history. It never switches models, connections, or keys on its own, and it states what a model supports before a request is sent.

**Additive and reversible by default.** Finished messages and earlier attempts remain intact across retries and regenerations; handwritten summary edits and manual titles are protected from automatic overwrites; imports from shares or manual backups only keep or add without deleting or duplicating existing work. Destructive deletions list their full scope first and take an automatic backup before proceeding.

**Clear trust boundaries.** External inputs—web pages, third-party tool output, and quotes captured outside the app—are marked untrusted in the model's context. Remote resources in rendered Markdown stay blocked by default, actions with external reach or side effects pause for explicit approval, and shares default to structure-only self-contained files with zero external network dependencies.

---

## 5. Engineering in service of the craft

**UI independence and clean boundaries.** Domain rules (`Core`), use cases and generation coordination (`Application`), persistence and protocol adapters (`Infrastructure`), and views (`Desktop`) maintain a strict one-way dependency boundary. Answers continue generating across page switches and live language switches because generation belongs to the application layer, not to a view.

**Evolve through deliberate seams.** New capabilities land on explicit seams—content blocks, model capability declarations, source-level redaction, and a versioned exchange format—described in the [evolution guidance](evolution.md). Architectural rules and documentation invariants are pinned by automated tests so structure does not erode as features accumulate.

**Verify against real use.** Software this interaction-heavy cannot be judged by feature counts or visual complexity alone. Every change earns its place by holding up in daily reading, branching, returning, and sharing.
