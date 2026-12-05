# Ask from anywhere on Windows: the trial

**Status:** trial, 2026-12-06. Not agreed and not merged. It lives on the branch `claude/windows-ask-anywhere-a2e388` and can be dropped as a whole. It builds what the [estimate](ask-anywhere-windows-linux.md) describes for Windows. The owner could not test on Windows for that day, so everything below was checked by automated tests and a Windows publish on the Mac. Nothing ran on Windows hardware.

**Related:** the [estimate](ask-anywhere-windows-linux.md); [ask-anywhere.md](../design/ask-anywhere.md) §3; requirements §10.11.1 and architecture §18, with the proposed Windows text in its own commit on the branch.

## What is built

Every part runs only behind the existing platform checks (`OperatingSystem.IsWindows()`). macOS takes the same paths as before.

| Part | How | Where |
| --- | --- | --- |
| Global shortcut | `RegisterHotKey` on a message-only window. Ctrl+Alt+Q by default. "Taken" when another application holds it | `Infrastructure/Platform/WindowsGlobalShortcut.cs` |
| Reading the selection | UI Automation through source-generated COM: the focused element, then up to six parents, for a text pattern; then `GetSelection`. It runs on its own thread with a 1.5 s limit. The first read of an application waits up to 0.7 s for it to wake its accessibility tree (Chromium does this) | `WindowsUiAutomation.cs`, `WindowsSelectionReader.cs` |
| An elevated application | Its integrity level is read first. If it runs above Mindweave, it is not asked, and the rectangle opens, as when nothing is selected | `WindowsNative.cs`, `WindowsSelectionReader.cs` |
| Where it came from | The foreground window and its title. The application's name is the executable's description, then its product name, then its file name. Store apps are seen through their inner window, not ApplicationFrameHost | `WindowsNative.cs` |
| The box near the pointer | `GetCursorPos`, in the same physical pixels Avalonia places windows in | `Desktop/Services/PointerLocation.cs` |
| Focus back | `SetForegroundWindow` on the window that was in front, if it still exists | `WindowsSelectionReader.cs` |
| Tray icon | The existing `TrayIcon`, with a white glyph for a dark taskbar and a black one for a light taskbar. The theme is read from the registry and again when the system's colours change. The waiting count is a badge in the lower right. Left click opens the main window; right click shows the menu | `Views/Quotes/MenuBarIcon.cs`, `OutsideQuoting.cs`, `Services/TaskbarTheme.cs` |
| Running without a window | Closing the main window keeps Mindweave running on Windows too. The tray icon and a second launch bring the window back | `App.axaml.cs` |
| The rectangle | Mindweave's own overlay: one picture of all screens (GDI), then a borderless window over each screen showing it dimmed. Drag with the left button; Esc or a right click leaves; a click under 4 px is not a drag | `Services/ScreenGrab.cs`, `Views/Quotes/RectangleOverlayWindow.cs`, `OverlayScreenCapture.cs` |
| Text recognition | `Windows.Media.Ocr` with the user's profile languages, through raw WinRT ABI calls from the cross-platform build. Spaces that Windows puts between Chinese or Japanese characters are removed | `WindowsTextRecognizer.cs` |
| Pasting a screenshot | No new code: the panel's existing paste reads Avalonia's clipboard bitmap | — |
| Start at sign-in | A value under `HKCU\…\Run`, one per channel ("Mindweave", "Mindweave (dev)", …). If the user turned it off in Task Manager, Settings say so and point there | `WindowsLoginItem.cs` |
| UI text | Windows versions of the texts that named macOS, the menu bar or ⌃⌥: "Ctrl+Alt+Q", "tray", "Windows Settings › Apps › Startup". The macOS texts are unchanged | `Text/UiText.Quotes.cs` |

## What was checked, and how

- **Interfaces against Windows metadata.** Before writing the COM and WinRT calls, a scratch project read the real Windows metadata and confirmed every interface id and every method slot used. Tests on the branch pin the same slots, so a shifted method fails a test on any machine.
- **Build.** The Mac build is clean with warnings as errors. `dotnet publish src/Mindweave.Desktop -c Release -r win-x64 --self-contained` succeeds.
- **Tests that run everywhere.** With fakes for the system: the shortcut's keys and modifiers, registration, "taken", replacing a shortcut, presses and dispose; the reader's elevated case, first-read wait, a hanging application, a failure, focus back and the naming rules; OCR line joining and scaling; the login item's states and channels; the overlay (a headless drag cuts exactly the dragged pixels from a faked screen picture; Esc and a click do not); the tray icon's colours and badge; the shortcut as Windows writes it.
- **Tests that run only on Windows** (skipped on the Mac): registering a real hot key, a real UI Automation call, this process's name and level, a real screen picture, real English OCR.
- **Suites.** `scripts/test.sh quick`: Core 962, Architecture 47, Infrastructure 1840 passed. The Desktop quoting tests: 53 passed. The full suite was not run (it waits for a slot from the dispatcher).
- **Independent review** of the interop code by a second agent. It confirmed the interface slots, the WinRT signatures, the DPI handling and the Run key. It found two defects, both fixed: after a restore or "erase all" the shortcut would have stayed held by the old session's window, which only its own thread may destroy; and on a small screen beside a large one, an overlay could have gone full screen on the large one. Neither can be tested off Windows, so hand tests 8 and 12 cover them.

## Hand tests on the Windows machine

Each step is normal use. Run a Release build from the branch, with its own data folder.

1. **Shortcut.** Press Ctrl+Alt+Q in another application: the box opens near the pointer. If the keyboard layout has AltGr (German, Polish), check whether AltGr+Q still types its character.
2. **Reading a selection.** Select text and press the shortcut in Edge, Chrome, Word, Notepad, an Electron app (VS Code, Slack) and an older Win32 app. Note which give the text and which go to the rectangle. Do the first press in Chrome right after it starts: it should still read.
3. **Where it came from.** Under each quote: the application's name and the window title. Try a Store app (Settings, Calculator).
4. **An elevated application.** Run Notepad as administrator, select text, press the shortcut: the rectangle opens.
5. **Focus.** Type a note, press Enter: the other application is in front again, with its selection.
6. **Tray.** The icon is readable on a dark and on a light taskbar, and changes when the theme changes. The count badge shows the waiting quotes. Left click opens the window; right click shows the menu.
7. **Running without a window.** Close the main window: Mindweave keeps running and has no taskbar button. The tray icon and launching it again bring the window back. Quit from the tray menu quits.
8. **Rectangle.** On two screens with different scales, best a small one beside a large one: each screen is covered by its own picture; drag on each screen; the picture matches what was dragged, sharp, not shifted. Esc and a right click leave without a quote. A video in a browser with protection comes back black and is refused.
9. **Text recognition.** A rectangle over Chinese text and over English text: the recognized text is right. Without a Chinese language installed, Chinese is not recognized; that is expected.
10. **Pasting a screenshot.** Win+Shift+S, then paste into the panel: the picture is added.
11. **Start at sign-in.** Turn it on in Settings, sign out and in: Mindweave starts in the tray. Turn it off in Task Manager › Startup apps: Settings say so.
12. **After a restore.** Restore a backup in Settings, then press the shortcut in another application: the box opens, and Settings do not say the shortcut is taken.

## Decisions taken for the owner

The estimate left three decisions to the owner. The trial took its suggestions. Each is marked in the code.

1. **The shortcut stays Ctrl+Alt+Q.** On AltGr layouts it takes AltGr+Q away from typing. The user can change it in Settings. Another default (with Shift or Win) is a one-line change.
2. **The rectangle is Mindweave's own overlay**, not the Snipping Tool link: it knows when the user leaves, and it never reads a picture copied by chance. **No new target framework or project:** OCR is called through the WinRT ABI from the existing `net10.0` build, so the build and publish scripts do not change.
3. **No Ctrl+C fallback** when UI Automation gives nothing. The rectangle takes over instead, as on macOS. A fallback can be added later if the survey in hand test 2 shows too many applications that do not answer.

## Known gaps

- The permission rows in Settings show "Allowed" on Windows, since nothing is asked. Hiding them needs a change in the settings page, which another line of work holds now.
- OCR uses only the languages in the user's profile.
- The Windows-only tests have not run on CI's `windows-latest`. They may need small changes there.
