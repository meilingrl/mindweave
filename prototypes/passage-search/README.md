# Passages in the user's search

Status: a throwaway prototype, started 2026-12-06. It compares two places for the passages found by keyword and meaning (design ask-anywhere.md §7, first increment step 2; requirements §10.11.3, item 6), so the owner can choose before the search is built.

## Run

From the repository root:

```sh
MINDWEAVE_SCREENSHOT_DIR=prototypes/passage-search/screenshots \
  dotnet test tests/Mindweave.Desktop.Tests -m:4 --filter "FullyQualifiedName~PassageSearchShots"
```

`PassageSearchShots` (category Trial) seeds the usual network (蒸汽机, 火车起源, 火箭号速度, 铁轨) and types 速度 into the search box, so the title 火箭号速度 is matched and ringed as today. The passages are fixed text; nothing is embedded. It draws each direction three times, in light and dark Chinese and light English (1280×820): `passages-<a|b>-<results|searching|unavailable>-<theme>-<lang>.png`. Screenshots are not committed.

## Shared by both

- The search box is wider (200 instead of 120) and says 查找标题与内容 / Find titles and passages.
- **标题** first, at once while typing, as today: each matching dot, with the dot colour of the search ring. Clicking one selects the dot, as Enter does now.
- **段落** below, after Enter (one embedding request per search, never per keystroke): up to eight, best first. Each says where it is (an icon, the conversation or summary or attachment name, and 提问 / 回答 / 总结 / 附件) and up to three lines of the passage. The words searched for are marked with the colour of "return to source". The whole row is the jump.
- While meaning is still searched: a spinner and 正在按语义查找…; keyword passages are not held back by it.
- At the end, quiet: 按关键词与语义找到。, or, in the warning colour, 语义检索不可用，以上按关键词找到。 With no model for search by meaning, the passages are by keyword only and the line is not shown.
- The jump: a question or answer opens its conversation at that message, highlighted as "return to source" does; a summary opens the summary page at that part; an attachment opens the attachment viewer at that passage.
- Escape or clearing the box ends the search.

## The directions

- **A · In the details' place.** The results take the right-hand panel while the search is on, at its width (280). The canvas stays whole and the matched dots keep their rings. Selecting a dot from the canvas shows its details again; the results come back with the next Enter. Narrow: three lines of each passage, about 13 Chinese characters a line.
- **B · Under the search box.** The results drop down under the box, 460 wide, over the canvas, like a menu. The details stay as they are. Two lines of each passage, about 30 characters a line. Clicking outside closes them; the canvas is partly covered while they are open.

## Chosen

A, the results in the details panel (the owner, 2026-12-06). As built, `PassageSearchPanelShots` (category Trial)
draws the real panel with `MINDWEAVE_SCREENSHOT_DIR` set.
