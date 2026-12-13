# P7: quoting from outside

Audited commit: `0bb7a90` (version 0.9.0). Reading only: nothing was built, run or tested. Every claim about Windows is read from code.

## The promise

Quoting from outside takes only what the user pointed at, keeps it until it is sent or dropped, and never captures or sends anything silently.

The one question: where can this promise break?

## What was read

Whole files:

- `src/Mindweave.Application/Quotes/` (all seven files), `Preferences/QuoteSettings.cs`.
- `src/Mindweave.Infrastructure/Platform/`: `SelectionReaders.cs`, `WindowsSelectionReader.cs`, `WindowsUiAutomation.cs`, `ScreenPictures.cs`, `GlobalShortcuts.cs`, `LoginItems.cs`, `WindowsLoginItem.cs`.
- `src/Mindweave.Infrastructure/Sqlite/`: `SqlitePendingQuoteStore.cs`, `QuoteJson.cs`, `StorageFailures.cs`.
- `src/Mindweave.Desktop/Views/Quotes/`: `OutsideQuoting.cs`, `OverlayScreenCapture.cs`, `RectangleOverlayWindow.cs`, `QuotePanelWindow.axaml.cs`, `QuoteBoxWindow.axaml.cs`.
- `src/Mindweave.Desktop/ViewModels/Quotes/` (all four files), `ViewModels/Conversations/Composer.cs`, `ComposerQuote.cs`, `ViewModels/Pages/QuotingSettingsPanel.cs`, `Services/QuotingShortcut.cs`, `Services/ScreenGrab.cs`.
- `docs/design/ask-anywhere.md`, `docs/design/ask-anywhere-windows.md`, requirements §10.11.1, architecture §18.1 to §18.3.

In part (the paths a trail led to):

- `WindowsGlobalShortcut.cs` lines 1 to 125; `WindowsTextRecognizer.cs`, `MacNative.cs` and `WindowsNative.cs` were searched for temporary files, the clipboard, simulated keys and log messages, and their public members were listed. They were not read line by line.
- `Application/Resources/ResourceService.cs` (keep, release, send, clean-up), `Infrastructure/Sqlite/SqliteResourceStore.cs` (delete paths), `SqliteWorkspaceStore.cs` (delete), `Application/Workspaces/WorkspaceDeletion.cs`, `Migrations/SchemaMigrations.cs` (the `resource` and `pending_quote` tables, migration 26).
- `Application/Conversations/ConversationService.cs` (the checks of a question, pictures, the run plan and the web run), `Core/Conversations/ContentBlock.cs` (the quote, its source, the quote section), `Application/Reading/ReadingStateService.cs` (draft quotes), `Desktop/App.axaml.cs` (staying running), `Sqlite/SqliteManualBackupStore.cs`, `Application/ManualBackup/ManualBackupService.cs`, `SqliteEmbeddingStore.cs` and `SqlitePassageStore.cs` (which rows they read).
- Tests, by name and the parts that matter: `PendingQuoteTests`, `PictureQuoteTests`, `OutsideQuoteUiTests` (both files), `QuoteFlowTests`.

The trail left the starting list twice: to workspace deletion (P7-1), and to the stores behind search by meaning and the manual backup (found sound).

## Tried and found sound

- **Reading happens only on a press.** The macOS reader asks the application in front for `AXSelectedText`, then a web view's marker range, and nothing wider (`SelectionReaders.cs:242-282`). The Windows reader asks the focused element or the nearest parent with a text pattern for its selection only (`WindowsUiAutomation.cs:58-115`). Neither has a clipboard fallback or sends keys. The macOS timer that runs every 500 ms only sets `AXManualAccessibility` and reads no text (`SelectionReaders.cs:160-217`).
- **Mindweave itself is never read**, and an elevated Windows application is not asked (`WindowsSelectionReader.cs:85`, `:98-103`).
- **The clipboard is read only on a paste in the panel**, and only a clipboard with a picture and no text becomes a quote (`QuotePanelWindow.axaml.cs:48-79`).
- **The rectangle.** macOS uses `screencapture -i -o -x` to a file in the temporary folder, deleted in `finally` (`ScreenPictures.cs:71-121`). Windows pictures all screens into memory, shows them dimmed and keeps only the dragged part (`OverlayScreenCapture.cs:52-113`). Nothing is written to disk before Return. A blank picture is refused.
- **Nothing is kept before Return.** The box adds only in `KeepAsync`; Esc and closing keep nothing (`QuoteBoxViewModel.cs:172-200`). A quote counts as kept only after its row is written (`PendingQuotes.cs:207-230`); a failed write says so in the box.
- **Nothing is sent before Send.** Text recognition runs on the machine. A waiting picture has a derivative of kind `ocr` and no chunks (`ResourceService.cs:465-466`), and the index for search by meaning reads chunks and message blocks, so a waiting quote is not embedded. A manual backup package carries only resources a message refers to (`ManualBackupService.cs:175-182`).
- **After Send.** A quote from outside goes as numbered material in one section its text and window title cannot close (`ContentBlock.cs:233-256`; pinned by `PendingQuoteTests`). A picture goes as its recognized text to a model without image input, and is refused when it has none. The search before an answer is built from the typed words, the title and a branch's passage, never from a quote taken outside (`ConversationService.cs:1174-1192`), so the P5-2 defect of the earlier batch has no twin here.
- **Sent means gone from the list, kept means still there.** The panel removes exactly the quotes the question took, from the list as it is at that moment (`QuotePanelViewModel.cs:159`, `PendingQuotes.cs:161-195`; pinned by `A_change_from_an_older_copy_...`). A refused or failed send leaves them waiting.
- **Logs** hold lengths, error codes and the application's name, never the text or the window title.
- **Start at login** is off until the user turns it on, and is read from the system each time.

Seen, and not reported because no way for a user to cause it was found:

- If reading the waiting quotes fails at start, the list starts empty and says nothing (`PendingQuotes.cs:48-60`, `OutsideQuoting.cs:145`). The next kept quote then replaces all stored rows (`SqlitePendingQuoteStore.cs:36`). It needs a read error on a database that just opened.
- "Add the waiting quotes" in a composer removes them from the waiting rows at once, and the composer's rows are written up to 500 ms later (`WaitingQuotesOffer.cs:64-78`, `ReadingStateService.cs:432`). A crash inside that half second loses them. A normal quit flushes.

## Findings

### P7-1: Deleting a workspace drops the screen pictures that wait in it, and then no quote can be kept

**What the user does.** With workspace A open, the user presses the shortcut with nothing selected, drags a rectangle and keeps the picture. The item counts 1. Later, before asking about it, the user deletes workspace A. The waiting list is not tied to a workspace anywhere in the interface: the panel offers every workspace as a target.

**What goes wrong.**

1. The waiting picture is deleted with the workspace, and nothing says so. The delete dialog does not count it. After the next start the item shows one quote fewer.
2. Until that restart, the list in memory still holds the picture. Every later keep from the shortcut writes the whole list again, the dead picture included, and the database refuses it. The box stays open with no message; the new quote is not kept. Removing another quote in the panel fails the same way, silently. Only removing the dead picture itself, or a restart, ends it.
3. The same holds for a picture quote moved into the composer of a conversation in workspace B while its picture belongs to workspace A.

**The path.**

- The picture becomes a resource of the workspace in use, with no conversation: `OutsideQuoting.cs:284-286`, `PendingQuotes.cs:127`, `ResourceService.cs:423-431`.
- `resource.workspace_id` is `ON DELETE CASCADE` (`SchemaMigrations.cs:572`), and `pending_quote.resource_id` is `ON DELETE CASCADE` (`SchemaMigrations.cs:866`). `SqliteWorkspaceStore.DeleteAsync` ends with `DELETE FROM workspace` (`SqliteWorkspaceStore.cs:125`), so both rows go.
- `WorkspaceDeletionService.DeleteAsync` (`WorkspaceDeletion.cs:67-107`) neither looks at waiting quotes nor tells `PendingQuotes`; `LoadAsync` is called only from `OutsideQuoting.Rebind` (`OutsideQuoting.cs:145`).
- The next keep: `PendingQuotes.AddAsync` writes `[.. _quotes, quote]` (`PendingQuotes.cs:83-84`); `SqlitePendingQuoteStore.SaveAsync` inserts every row with its `resource_id` (`SqlitePendingQuoteStore.cs:36-45`); the foreign key fails. A constraint error is not a storage condition (`StorageFailures.cs:12-25`), so it stays a `SqliteException`; `PendingQuotes.WriteAsync` catches only `StorageWriteException` (`PendingQuotes.cs:221`), and `QuoteBoxViewModel.KeepAsync` catches nothing (`QuoteBoxViewModel.cs:172-196`). The exception ends at the UI guard, which shows a general error in the main window, which may be closed.
- The composer's rows are written the same way: `SqliteReadingStateStore.cs:93-98`.

**How bad for the promise.** "Keeps it until it is sent or dropped" breaks: a kept quote goes without the user dropping it. Then the way in breaks too, with no reason given. The backup made before the workspace delete still holds the picture, but only a whole restore brings it back. No test covers a workspace deleted while a picture waits (`PictureQuoteTests` checks only the clean-up at start).

### P7-2: A selection longer than 20,000 characters is cut when it is kept, and nothing says so

**What the user does.** In a browser or a reader the user selects a long article or a whole document (about 3,500 English words, or 20,000 Chinese characters, and more), presses the shortcut and presses Return. Then they ask "summarize [1]".

**What goes wrong.** Only the first 20,000 characters are kept. The box shows the first 600 characters with "…" for any long selection, so a cut one looks the same as a whole one. The panel, the composer and the sent message say nothing either. The model answers about the first part as if it were all. A note over 2,000 characters is cut the same way.

**The path.**

- `PendingQuotes.AddAsync` cuts the text: `Cut(text, QuoteBlock.MaxText)` (`PendingQuotes.cs:83`, `:255`); the limit is `ContentBlock.cs:74`. A picture's recognized text and the note are cut at `PendingQuotes.cs:127`, `:140`, `:253`.
- The outcome is `Kept` either way, so `QuoteBoxViewModel.KeepAsync` closes the box (`QuoteBoxViewModel.cs:183-188`). The comment at `QuoteBoxViewModel.cs:36` says "the whole of it is kept".
- On Windows each range is read up to `MaxText + 1` characters (`WindowsUiAutomation.cs:108`), then cut the same way.
- A passage quoted inside a conversation that is too long is refused with a reason instead (`ConversationService.cs:852`; `QuoteFlowTests` line 125). Only the quote from outside is cut without a word. No test pins the cut.

**How bad for the promise.** "Takes what the user pointed at" breaks quietly: less is taken than was pointed at, and the user cannot tell. Requirements §10.11.1 ("nothing is cut silently") speaks of the context capacity, but the user's expectation is the same here.

### P7-3: A rectangle is labelled with the window that was in front, not with what was pictured, and that window's title is sent

**What the user does.** With a mail window in front and nothing selected, the user presses the shortcut and drags the rectangle over a chart in another application, perhaps on a second screen. On macOS they may also press Space and click any window. They keep the picture and send a question.

**What goes wrong.** The quote reads "picture from Mail — (the subject of the open message)". The application and the window title of the window the user did not point at are stored in the quote, sent to the model as where the picture came from, and stay in the message, a share and a backup. The model is told a wrong source. The line is shown under the picture in the box and the panel, so it is not hidden, but nothing lets the user correct it short of discarding the quote.

**The path.**

- The source is read at the press from the application in front and its focused window: `SelectionReaders.cs:119-132` (macOS), `WindowsSelectionReader.cs:84-92`, `:124` (Windows).
- `OutsideQuoting.PressedAsync` passes that source to the rectangle (`OutsideQuoting.cs:204-216`, `:241`), and the box for the picture takes it unchanged (`OutsideQuoting.cs:286`, `QuoteBoxViewModel.cs:148`, `:181`).
- The rectangle is not bound to that window: `screencapture -i` (`ScreenPictures.cs:75`) and the Windows overlay over every screen (`OverlayScreenCapture.cs:65-88`).
- The source goes to the model with the quote: `ModelPhrases.QuoteOrigin` (`ModelPhrases.cs:93-101`), `ContentBlock.cs:240`.

**How bad for the promise.** The least of the three. It takes a window title the user did not point at and sends it, visibly. It matters when the front window's title is private (a mail subject, a document name) and the picture is of something else.
