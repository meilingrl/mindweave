# Charts in answers (agent platform phase 5)

**Basis.** Requirements §10.4.7 (phase 5, charts and diagrams) and architecture §15.15. The owner settled the scope on 2026-12-06: the app draws charts itself from Mermaid text the model writes; no images from the model, no image generation, no tool and no service; Markdown tables stay as they are; audio is a later phase. This file records how it is built.

## 1. What the user sees

- A complete fenced block marked `mermaid` in an answer or a summary is drawn as a chart where the block stands. Above it, on the right, three quiet buttons: “复制” (Copy), “存为图片” (Save as image) and “显示文字” (Show text), which turns into “显示图表” (Show chart).
- While the block is still being written (the fence is open), it shows as an ordinary code block. It becomes a chart when the closing fence arrives.
- A block that cannot be drawn shows its text as an ordinary code block, with one quiet line above it: “未绘制：第 3 行无法识别。” (Not drawn: line 3 is not understood.), or the kind that is not drawn, or that the chart is too large.
- The chart takes the app's colours in light and dark and redraws when the theme changes. Colours, styles and classes in the text are ignored.
- A chart wider than the answer column scrolls sideways inside its card; the page never scrolls sideways.
- Selection, branching, anchors, export, sharing and the model's context all see the block's text. Only the screen draws it.

## 2. The approach: the app's own reader, layout and drawing

The app reads the Mermaid text itself, lays the chart out itself and draws it with Avalonia's drawing context. Nothing else is involved: no web view, no browser, no script engine, no external program and no new package.

Why:

- **Nothing from the model runs** (§10.4.7 rule 1). Mermaid's own library is JavaScript; drawing with it means feeding model text into a browser engine that parses HTML in labels. A reader that only builds data records cannot run anything.
- **Both platforms, offline, the same way.** A web view behaves differently on macOS and Windows and needs the library shipped and loaded locally. Plain Avalonia drawing is identical on both and needs nothing at run time.
- **The app's look.** Fonts, text size, colours and the theme switch come from the same resources as the rest of the answer.
- **Small enough to own.** Models write a small part of Mermaid for answers. Six kinds with a known subset each is a reader and a layout per kind; anything outside the subset falls back to the text, which is always correct.

The cost: the subset is ours to keep, and layouts are simpler than Mermaid's. A text the app does not understand is never drawn wrongly; it shows as text with the line named.

## 3. The subset that is read

`MermaidReader` takes the block's text, drops what never affects the drawing, and hands the rest to the reader for its kind. Common to all kinds (`MermaidText`):

- Front matter between `---` lines: only `title:` is kept. `%%{…}%%` settings and `%%` comments are dropped. Blank lines are skipped.
- Labels: surrounding quotes and backticks are removed; `<br>` becomes a line break; other tags are dropped; `**` and `*` emphasis marks are dropped; Mermaid's entity codes such as `#quot;` and HTML entities are decoded.
- A `;` ends a statement only outside quotes and brackets, and not when it ends an entity.
- A line the reader does not understand fails the whole block with its line number (§1). A kind other than the six fails with the kind's name.

### 3.1 Flowcharts (`flowchart`, `graph`)

Directions `TB`, `TD`, `BT`, `LR`, `RL`. Node shapes: `[ ]`, `( )`, `([ ])`, `[[ ]]`, `[( )]`, `(( ))`, `((( )))`, `{ }`, `{{ }}`, `>]`, `[/ /]`, `[\ \]`, `[/ \]`, `[\ /]`, and the newer `A@{ shape: …, label: … }`. Links: `-->`, `---`, `-.->`, `==>`, `~~~`, longer forms (`--->`), both ends (`<-->`), circle and cross ends (`--o`, `--x`), labels as `-->|text|` or `-- text -->`, chains (`A --> B --> C`) and `&`. `subgraph … end`, nested, with an id and a title; a link to a subgraph goes to its first or last member. `style`, `classDef`, `class`, `linkStyle`, `click`, `accTitle`, `accDescr` and `:::class` are read and ignored.

### 3.2 Sequence diagrams (`sequenceDiagram`)

`participant` and `actor` with `as` aliases, `create`; participants are also made by their first message. Messages `->`, `-->`, `->>`, `-->>`, `-x`, `--x`, `-)`, `--)`, `<<->>`, with `+` and `-` activation marks (read, not drawn). Notes `left of`, `right of`, `over A` and `over A,B`. Blocks `loop`, `alt`/`else`, `opt`, `par`/`and`, `critical`/`option`, `break`, `rect` (drawn as a plain frame). `autonumber` and `title`. `box` groups are read and not drawn.

### 3.3 Mind maps (`mindmap`)

A tree by indentation; the first node is the root and a second root fails. Shapes `[ ]`, `( )`, `(( ))`, `)) ((`, `) (`, `{{ }}`; a plain node is drawn rounded. `::icon(…)` and `:::class` are ignored.

### 3.4 Timelines (`timeline`)

`title`, `section`, `period : event : event`, and continuation lines `: event` that add to the period above.

### 3.5 Pie charts (`pie`)

`pie`, optional `showData` and `title` (on the same line or the next), slices `"label" : value`. Negative values fail; a pie whose values add to zero fails.

### 3.6 Bar and line charts (`xychart-beta`, `xychart`)

`horizontal`, `title`, `x-axis` with a title and a list of categories or a `min --> max` range, `y-axis` with a title and an optional range, any number of `bar […]` and `line […]` series with optional names. Without categories, they are numbered from 1.

## 4. Limits

A block larger than these is not drawn and says it is too large: 20,000 characters; flowcharts 150 nodes, 300 links and a link length of 3 (`-->` and `---` are length 1 and each extra dash, dot, equals sign or tilde adds 1, so `---->` and `-----` are 3, with a label or without); sequence diagrams 20 participants and 300 steps; mind maps 200 nodes; timelines 60 periods and 300 events; pie charts 40 slices; bar and line charts 100 categories and 10 series. They keep layout time small on the UI thread; a chart in an answer is read for explanation, and anything larger is unreadable at the column's width anyway. A link's length multiplies the ranks it crosses, and with them the layout's work, so it has a limit of its own: 3, the range Mermaid documents (lengths 1 to 3). The cost was measured on the development Mac on 2026-12-10 with the heaviest flowchart found within the other limits: a chain of 143 links, 148 links across the whole chain, and one crossing that no order removes, so all twelve ordering sweeps run. With links of length 3 a Release build lays it out in 0.35 to 0.55 s, against 0.10 to 0.16 s with links of length 1 and 0.6 to 0.9 s at length 5, the limit until 2026-12-11; a Debug build takes 0.3 to 0.7 s at length 1 and 1.8 to 2.8 s at length 5, and was not timed at length 3. The ranges come from other work running on the Mac at the time. At length 5 its scene is 39,427 pixels tall with 639,564 curve points, against 11,936 pixels and 128,196 points at length 1. The layout runs on the UI thread each time the conversation opens and each time the font changes.

## 5. Layout

Each kind is laid out into a `Scene`: a size and a list of shapes, lines, text, wedges and dots, with colours named by role (`Ink`) rather than by value. Text is measured with the same font and size the canvas draws with, so a label always fits its box. Layout tests measure with fixed-width text instead.

### 5.1 Flowcharts

A layered layout:

1. Links that close a cycle are turned round for layout (a depth-first search from the sources), and drawn back the right way.
2. Each node gets a layer by its longest path from a source. A labelled link takes a layer of its own for its label, so the label sits between its nodes.
3. Links longer than one layer pass through invisible points on each layer between.
4. The order within each layer comes from repeated sweeps by the average position of neighbours, keeping each subgraph together, and keeps the order with the fewest crossings.
5. Positions: each node is moved toward its neighbours' average, with its order and gaps kept exactly (an isotonic fit), over several rounds.
6. Links are drawn as smooth curves through their points and clipped at each node's outline. Subgraphs are drawn as frames around their members, with their titles in the top left.

`LR` and `RL` swap the axes; `BT` and `RL` mirror them.

### 5.2 Sequence diagrams

Participants in columns at their widest label's distance; messages, notes and block headers in rows from top to bottom; a message to itself is a small loop; block frames span the participants they touch. Participants are repeated at the bottom.

### 5.3 Mind maps

The root in the middle, its branches split between the right and the left by size, each subtree stacked by its height. Each first-level branch takes one series colour, and its children take a tint of it.

### 5.4 Timelines

Periods as columns along a horizontal axis, sections as bands above them in one colour each, events as cards below each period, joined by dotted links that stop at each card.

### 5.5 Pie charts

Slices clockwise from the top, a legend to the right with the share and, with `showData`, the value.

### 5.6 Bar and line charts

A value axis ending on round numbers (steps of 1, 2 or 5 times a power of ten) unless a range is given; bars of several series side by side in each category; lines with dots through the middle of each category; a legend below when any series has a name.

## 6. Drawing and the view

- `ChartExtension` runs on every parse of the shared Markdown pipeline and replaces each closed `mermaid` fence with a `ChartBlock`, which is still a `FencedCodeBlock`. Everything else that reads the document sees an ordinary code block.
- `ChartBlockNode` hosts LiveMarkdown's own code block node, fed a plain copy of the block, and puts it inside a `ChartView`. The text mode and the fallback are therefore exactly the ordinary code block, with its selection, anchors and copy button.
- `ChartView` reads and lays out the block once per text change, and shows the `ChartCanvas` inside a horizontal scroll viewer. A failure while laying out is logged and shows the text with the generic note.
- `ChartCanvas` draws the scene. Colours come from the theme's `Chart*` resources (`Themes/ChartColors.axaml`), eight series colours and a tint opacity for each theme, looked up at draw time, so a theme switch only redraws.
- “复制” (Copy) puts the picture and the Mermaid text on the clipboard together. “存为图片” (Save as image) asks where to save a PNG named after the chart's title. Both draw the same scene at twice its size onto the chart background.

## 7. The model's side

The answer instructions (version 4) carry one line: when a diagram or a simple chart helps, write a `mermaid` block of one of the six kinds; Mindweave draws it; never use images. It costs about 60 estimated tokens in each language.

## 8. Tests

- `MermaidReaderTests`: each kind's subset, links and arrows, labels, comments and front matter, kinds not drawn, the failing line, and the limits.
- `ChartLayoutTests`: every kind lies inside its scene; flowchart nodes never overlap in four directions; direction; a cycle's link points back; labels do not cover nodes; slices make a whole circle; round axis ends; the isotonic fit.
- `ChartRenderingTests`: every kind drawn in an answer in light and dark, the fallback with its note, the text toggle, the clipboard and the image at twice the size, the theme switch, and that only a closed fence becomes a chart. With `MINDWEAVE_SCREENSHOT_DIR` set, they write a picture of each chart for review.
