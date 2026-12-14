# Review of README.zh-CN.md · 2026-12-09

14 problems. Every one was checked against its evidence; all hold. 7 are fixed in `README.zh-CN.md`, none is refuted, 7 are for the owner. Line numbers are those of the file before the fixes.

| Where | Problem | Outcome |
| --- | --- | --- |
| :16, :38 | 总结网络 is the requirement term, but the app never shows it: the page and sidebar entry are titled Mindweave (`UiText.SummaryNetwork.cs:10`; glossary in architecture §2.3) | For the owner: keep the term, or gloss it once, e.g. “总结网络（界面中显示为 Mindweave）”, in both READMEs |
| :21 vs :37 | Two words for the same person: 用户决定记录 and 项目所有者; in Chinese 用户 also reads as the product's users (README.md has the same split) | For the owner: pick one word for both lines and both READMEs; :21 may keep 用户决定, the name of the linked file |
| :37 | 文字间距 reads as letter spacing; the prototype compares answer typography as a whole, and the product names reading-text settings with 正文 (正文字号, 正文宽度) | Fixed: 正文间距. It keeps the prototype's name (“Text spacing”) and follows the product's pattern. The owner may still prefer 正文排版 (drafter's question 3) |
| :40 | 延迟回顾: 回顾 is the recap feature in the UI and the glossary; the English means coming back days later to look again | Fixed (Chinese only): “也不证明隔几天再回来看的价值” |
| :37 | 空间视图 appears nowhere; the UI and the glossary say “空间” (`UiText.SummaryNetwork.cs:80`) | Fixed: “空间”视图 |
| :34 | 选区分支 is a coined noun; the UI says “选中文字，创建分支” | Fixed: 从选区创建分支 |
| :24 | The pointer to `docs/reviews/README.md` is dead in the source package (export-ignored, `.gitattributes:11`) and on GitHub leads to development-line names | For the owner: drop the sentence from both READMEs, or keep it |
| :21 | The linked folder `claude-design-readiness-20261024-172436` carries an agent name; the package check does not match that name | For the owner: rename the folder and update every link (requirements.md and architecture.md included) in one commit, or keep it as a historical name |
| :19, :22, :36, :37 (linked documents) | Targets one click away carry development and agent names: evolution.md (“after discussion with Claude”, “two tracks ran in parallel”), the 2026-10-23 review (主Agent, 个人AGENTS), the API probe README (Codex 凭据, 最初 Codex 配置), the text-spacing README (`.claude/review-screenshots/`) | For the owner: the README text itself is clean. evolution.md is a living document and can be reworded in a change of its own; the others are frozen records |
| after :7 | Neither README says the app starts in English and how to switch (requirements §10.5; `CurrentLanguage.cs:10`) | Fixed: a line after :7 says the default is English and where to choose 简体中文 (first onboarding screen, 设置 › 外观 › 语言). README.md needs the matching line in the same commit |
| :9 | A first-time reader is not told what using the app takes: no ready-made download, .NET SDK 10, and a Chat Completions compatible service for asking (run-guide.md:5-8) | Fixed: a line after :9 from run-guide.md. README.md needs the matching line in the same commit |
| :7, :15-19 | Five Chinese link texts lead to English-only documents, with no warning | For the owner: add a marker such as （英文）, which the English README has no counterpart for (drafter's question 4) |
| :37 | Four more prototypes the owner judged from are not listed: app-icon and share-page (chosen baselines), details-panel and passage-search (under comparison); README.md has the same gap | For the owner: list them, at least the two chosen baselines, in both READMEs |
| :36 | 验证记录 can read as “all verified”; the Messages check was blocked (HTTP 502) and is undecided (`prototypes/responses-compat/README.md:60-67`) | Fixed: “前两者通过，Messages 受阻、兼容性未定”. README.md:34 needs the same change in the same commit |
