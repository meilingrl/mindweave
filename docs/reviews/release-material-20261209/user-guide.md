# Review of docs/user-guide.md (2026-12-09)

The review checked 240 claims and raised 30 problems. Each was checked against the source before the page changed.

| Where | Problem | Outcome |
| --- | --- | --- |
| §2 step 3 | The button reads **Create workspace** (创建工作区), not **Create** (`OnboardingView.axaml` `CreateButton`, `UiText.CreateWorkspace`). | Fixed. |
| §2, after the steps | **Skip introduction** does not create a workspace; it goes to step 3, and shows only on steps 1 and 2 (`OnboardingViewModel` `Skip`, `CanSkip`). Its tooltip says "Create a workspace right away" (`UiText.SkipOnboardingTip`), which misleads the same way. | Fixed in the guide. The tooltip is for the owner. |
| §3 step 2 | **Add connection** is hidden until a connection exists (`ModelConnectionsView.axaml`: `IsVisible="{Binding HasConnections}"`); before that the form below the list makes the new connection. | Fixed: the first connection uses the form; later ones start with **Add connection**. |
| §3, after the steps | The first model saved, or any model saved while none is current, becomes current (`ModelSettingsService.SaveAsync`). | Fixed. |
| §4 "While the answer runs" | The visible control is **Thinking** (思考过程) with a chevron; "Show thinking" is its tooltip (`ConversationView.axaml` `ReasoningToggle`, `UiText.ReasoningTitle`). | Fixed. |
| §4 "The bar beside the input box" | Pointing at the ring shows the figures; clicking it shows what they are made of (`ComposerView.axaml` `ContextRingButton`: tooltip, then a flyout). | Fixed. |
| §4 "After the answer" | **Take back and edit** is an icon button named by its tooltip; the question stays in place, folded, and is no longer sent as history (`TakeBackButton`, `UiText.TakeBackTip`). | Fixed. |
| §6 The sidebar, switcher | "Workspace list" is only the menu's screen-reader name (`UiText.WorkspaceMenuName`). | Fixed: plain "the workspace list", not bold. |
| §6 The sidebar, Explore | Explore returns to the last page of that area; the start page is only its first page (`Workbench.Navigate`, `EnsureHome`). | Fixed. |
| §6 Marks on a row | The mark is a small round "!" (`ConversationListView.axaml` `attention-badge`). | Fixed. |
| §6 Select several rows | **Select** is an icon toggle named by its tooltip (`SelectConversationsButton`, `UiText.SelectConversations`). | Fixed. |
| §8 Reading the picture, Recommended | The legend says **Recommended (dashed ring)** (推荐（虚线圆圈）), like the open-question mark (`UiText.LegendRecommended`, `LegendOpenMark`). | Fixed: legend wording; a recommendation is a separate dot joined by a dotted line to what it extends, the open-question ring sits around a conversation's own dot. |
| §8 Reading the picture, list | The legend also has the dash-dot line (link suggestion), the dotted line to what a recommendation extends, **Unread** and **Candidate update** (`SummaryNetworkHomeView.axaml` legend card). | Fixed: all four added. **Hollow: not explored yet** (`UiText.LegendUnexplored`), in the same legend, was missing too and is added. |
| §9 Extend | No button is called **Extend again**; a second **Extend** replaces the directions (`UiText.ExtendAgainTip`). "Extend again" is only the retry after a failure (`CreateExtendHints`). | Fixed. |
| §9 Extend | **Extend** shows only while **Recommended nodes in Mindweave** is on (`SummaryNetworkHomeViewModel.Extend.cs`: `_offer.Enabled`). | Fixed. |
| §10 By keyword | Without search by meaning there is no results list; the box marks and fades dots only (`ShowsSearch` needs `Search.IsOn`). | Fixed: the titles list moves to the search-by-meaning paragraph. |
| §10 By meaning, §25 | With search by meaning the box is wider and reads **Find titles and passages** (查找标题与内容) (`NetworkSearch.Watermark`, `BoxWidth`). | Fixed in both places. |
| §10 The model searches too | The visible control is the activity line with a chevron; "Show steps" is its tooltip (`RunActivityToggle`). | Fixed. |
| §11 step 5, §24 | On Windows a left click on the notification-area icon opens the window; the menu needs a right click (`OutsideQuoting.Start`). | Fixed in both places. |
| §11 Permissions on macOS | On macOS 14 and earlier the list is **Screen Recording** (install guide §3.5). | Fixed. |
| §11 Settings › Quoting, Start at login | The Quoting section shows on Windows too (`QuotingSettingsPanel.IsShown` is the shortcut's availability; the "macOS only" comment is out of date). On Windows, **Open System Settings** (打开系统设置) appears beside start at sign-in when Windows' own settings turned it off (`WindowsLoginItem`: `NeedsApproval`), though Windows calls that app Settings. The two permission rows show on Windows as allowed. | For the owner. The guide is unchanged. |
| §14 | Web search and all tools need the current model to support **Tool calls**; otherwise the globe is greyed out (`WebSearchSwitch`, `UiText.ToolsUnavailable`). | Fixed: a paragraph before the steps. |
| §16 Import | Only the question box takes a dropped file (as an attachment); a drop anywhere else imports, and nothing is imported while a dialog is open (`RootView.SharedFile`: `TopPrompt is null`). | Fixed. |
| §20 Delete | Deleting a conversation with branches, summaries or attachments deletes its branches and their summaries and attachments, removes their summary links, makes a backup first, and offers **Archive instead** (改为归档) (`UiText.ConversationDeleteContents`, `ArchiveInstead`; requirements §9.5). | Fixed. |
| §20 Delete a workspace | The visible text is **Delete…** (删除…); "Delete workspace…" is the tooltip (`WorkspacesView.axaml` `DeleteWorkspaceButton`). | Fixed. |
| §22 Remove all keys | Running answers stop, and MCP servers with secrets must be added again (`UiText.RemoveAllKeysQuestion`). | Fixed. |
| §22 Erase all data | The guide is right, but the product's dialog adds "or the copies the daily build’s script keeps" (日常构建脚本保留的副本) (`UiText.EraseAllNotReached`), which shows a development tool to every release user. | For the owner (UI text). The guide is unchanged. |
| §23 Where your data lives | A release build keeps its data in `…/Mindweave/release/` (`AppPaths`: `Path.Combine(root, "Mindweave", channel)`). Printing the path names a channel. | For the owner. The guide is unchanged. |
| §4, §8, §9, §11, §19 | The same page is "New conversation" in some places and "New exploration" in others. The UI itself uses both (`ConversationNames`, `UiText.RecommendQuestionsSetting`, `SummaryNetworkEmpty`, `QuoteTargetNew`); the guide follows the UI each time. | For the owner. The guide is unchanged. |
| §3 Provider list, protocol | "Anthropic (Claude)" and "Claude shows its reasoning" match the UI (`UiText.Connections`). Here Claude names a provider's models, not a development agent. | For the owner to confirm. The guide is unchanged. |

No problem was refuted.

## For the owner

1. **Skip introduction tooltip.** It says "Create a workspace right away; you can connect a model later in Settings" (直接创建工作区；模型可以之后在设置里连接), but the button only goes to the workspace step. Reword it, for example "Go straight to creating a workspace".
2. **Settings › Quoting on Windows.** The section shows on Windows too. Its button for start at sign-in uses the macOS name **Open System Settings**, where Windows says Settings. Decide whether the Windows label changes, and whether the guide mentions that case. The guide still says "Windows needs no permissions"; the two permission rows show there as allowed.
3. **Erase all data dialog names the daily build.** `UiText.EraseAllNotReached` says the erase does not reach "the copies the daily build’s script keeps". A release build shows this to everyone, against the rule that builds for others present only as Mindweave. Same item as note 8 of the install review.
4. **Data folder path.** A release build keeps its data in `~/Library/Application Support/Mindweave/release/` (Windows `%LOCALAPPDATA%\Mindweave\release\`). The guide prints the parent folder and says the items are "inside it", which is one level off. Print the full path (it names the channel), or say "a folder inside it; **Data folder** in Settings shows the exact path".
5. **New conversation or New exploration.** The sidebar button says New conversation; the setting "Recommended questions in New exploration", the network's empty text and the quote panel's "a new exploration" use the glossary term. Pick one name for the product; the guide will follow.
6. **"Claude" as a provider name.** Keep "Anthropic (Claude)" and "Claude shows its reasoning"? They name Anthropic's models, as the UI does, not a development agent.
