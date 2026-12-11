# Fixes after the owner's answers to round 4: what was done

One row per unit, added with the unit's commit. The answers are those of 2026-12-12; the options behind each are in [requirements-diff.md](requirements-diff.md), "Open choices".

| Unit | Item | What changed | Test | Commit |
| --- | --- | --- | --- | --- |
| Y01 | X01, the "Not in it" line, (c) | With content, the share dialog's "Not in it" line names each conversation whose summary stays home by both names: the one it leaves with and the summary's short name, e.g. “未命名会话（火车全程）” / “Untitled conversation (Whole line)”, so two untitled ones read apart. One name when the two are the same. New UI text `UiText.ShareSummaryLeftOutName` (both languages); `ShareViewModel.ShowContents` takes the short name from the offered conversation. Only that line: the dots, the share's title and the file are as built. No requirement change (the line never leaves the app). | Desktop `ShareContentUiTests.A_summary_left_out_is_named_under_what_is_not_in_the_file` now expects “未命名会话（第一台）”. Red before: “未命名会话”. Green: Desktop `ShareContentUiTests`, `ShareUiTests`, `UiTextCompletenessTests`, `ShareContentGalleryTests` with screenshots (30); `dotnet format` clean. | this commit |
