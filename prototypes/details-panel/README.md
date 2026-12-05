# Details panel polish

Status: a throwaway prototype, started 2026-12-05. It compares three directions for the details on the right of the summary network page (a dot selected). The owner's words: the layout and the order of the information "aren't good enough"; it feels cluttered, the key points don't stand out, and details like the font are not done well.

## Run

From the repository root:

```sh
python3 prototypes/details-panel/swap.py in      # puts the three directions into the view, hidden
MINDWEAVE_SCREENSHOT_DIR=prototypes/details-panel/screenshots \
  dotnet test tests/Mindweave.Desktop.Tests -m:4 --filter "FullyQualifiedName~DetailsPanelShots"
python3 prototypes/details-panel/swap.py out     # takes them out again; never commit the view with them in
```

`DetailsPanelShots` (category Trial) seeds one workspace: a summarized conversation with a long title and a long first question, a recap with three key points and four questions left open, a three-step source path with an unsummarized step, and one content link. It renders the panel as it is now and in each direction, at the default width (232) and at 300, in light and dark: a 1280×820 window, a tall one, a dot without a recap, and one sheet per width and theme with the four panels side by side (`sheet-<width>-<theme>.png`). Screenshots are not committed.

The directions show two pieces of the recaps line that are not built yet, as fixed text: the reason line (为什么写：…) and 写回顾. The dates in the meta line are fixed text too.

## What makes the panel cluttered now

1. **No hierarchy.** Five section labels (问题, 回顾, 未解决的问题, 来源路径, 关联) and four footnotes (the AI caption, 来源会话, 开始于) all use the same muted 12 px. A heading can't be told from a footnote. The title is 16 px regular, lighter than the overview's 16 px SemiBold.
2. **The order follows the data, not use.** 打开总结 and 回到来源会话继续 come last, under the path and the dates. In a 820 px window they are below the fold. The first screen is the title and four lines of the first question, which mostly repeats the title.
3. **The open questions take twice their room.** Each question is a padded row with 不感兴趣 on its own line: four questions make eight rows and four copies of 不感兴趣. Their left edges sit at three x positions (labels and bullets, question text +6, 不感兴趣 +8).
4. **Flat spacing.** 12 px between every block and 3–4 px inside; only 关联 has a divider. The recap's caption sits right above 来源路径 and reads as part of it.
5. **Narrow and tight.** At the default 232 px a line holds about 11 Chinese characters: the title wraps to four lines, each key point to three. Lines use PingFang's own pitch (1.4×), tight for wrapped text.
6. **Loose ends.** 未读 floats alone on a row. 来源会话：火车历史 repeats the path's previous step. Three button styles (primary, secondary, quiet 分享) stack, then a divider, then links and 关联到….

## The directions

Shared by all three: title 17 SemiBold with 24 px lines; section headings 13 SemiBold in the text colour; body 13.5 with 21 px lines; footnotes 12 muted with 17 px lines; one left edge; an open question is one row, the text asks it, a faint × on the right ends it (不感兴趣 as its tooltip and accessible name); the path is one breadcrumb line (火车起源 › 火车历史 › 早期机车瓶颈); the reason line and the AI caption are one footnote under the key points; 关联到… and 分享… sit together at the end.

- **A · Actions first, clear sections.** Title, one meta line (未读 · date · 来自「…」), the first question as a two-line quote, then 打开总结 and 回到会话 side by side. Below, sections divided by hairlines: 回顾, 未解决的问题, 来源, 关联. 写回顾 sits at the right of the 回顾 heading when there is no up-to-date recap. The eye gets: the title, then the two buttons, then the key points.
- **B · The recap leads, the rest folds.** Title, then the two buttons stacked. The recap sits on a white ground of its own, the one block to read. The open questions follow. The first question, the path, the dates and the links fold into one line, 详情：问题、来源、关联 1. The eye gets: the title, 打开总结, the key points. Least on screen; the path and links take a click.
- **C · Grouped cards.** The same order as A, but each group is a white card on the panel's grey: the header with the buttons, 回顾, 未解决的问题, then 来源 and 关联 together. The eye gets: four blocks, each with its heading. The clearest grouping, the most chrome; at 232 px the cards leave the narrowest text.

Where the recaps line's pieces go: the reason line is the footnote under the key points (all three); 写回顾 is at the right of the 回顾 heading (A, C) or on the "还没有回顾" line (B); the 有回顾 filter is in the toolbar beside the search, not in the panel.

## Chosen

2026-12-05: the owner chose A, with a default width of 280 px. The same day the owner dropped R2's reason line (requirements v0.53), so the built panel has no 为什么写 footnote; 写回顾 (piece B) sits at the right of the 回顾 heading.
