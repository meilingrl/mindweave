# Ask from anywhere on Windows and Linux: an estimate

**Status:** first draft, 2026-12-05. Not agreed. Written at the roadmap's request (roadmap stage 2), as a document only: no code was written or tried for it. It estimates what quoting from outside, built for macOS in quoting steps 2 and 3 ([ask-anywhere.md](../design/ask-anywhere.md) §7, D-058), needs on each platform, and how hard each part is.

**Related:** [ask-anywhere.md](../design/ask-anywhere.md) §3 (the platform table), architecture §18.1 and §18.3, [platforms.md](platforms.md) (Linux as a whole).

## Verdict

- **Windows: not clearly hard.** Most parts are small, and none needs a permission. Three parts are real work: reading the selection, the rectangle and text recognition. All three are bounded. The largest cost is not the code but trying it on the owner's Windows hardware: only a person can check another application's selection, the rectangle and the box near the pointer. A rough size is macOS steps 2 and 3 together, plus two rounds of hand tests on the Windows machine.
- **Linux: clearly hard, on Wayland.** Wayland is the default session on current Ubuntu, Fedora, GNOME and KDE. It does not let an application read where the pointer is, place its own window there, hold a global shortcut without the desktop's consent, read another application's selection, or bring another window forward. Stock GNOME has no tray either. On X11 all of this is ordinary, but X11 sessions are disappearing. Linux is also not a supported platform yet ([platforms.md](platforms.md), D-038: "Linux may be next; that is not decided"). The suggestion is to put Linux off, as the roadmap does for anything clearly hard.

## Windows, part by part

| Part | macOS as built | Windows | How hard |
| --- | --- | --- | --- |
| Global shortcut | Carbon hot key (`GlobalShortcuts.cs`) | `RegisterHotKey` on a message-only window created on the UI thread, whose messages Avalonia's loop already pumps. No permission. The system says when another application holds the combination | Easy |
| The shortcut itself | ⌃⌥Q | Ctrl+Alt+Q. Windows treats Ctrl+Alt as AltGr, and on some keyboard layouts (German, Polish) AltGr+Q types a character, so the shortcut would take that key away from typing. US and Chinese layouts are not affected. A decision for the owner: keep it, or choose a default with Shift or Win | Easy, one decision |
| Reading the selection | Accessibility API, with Electron made ready on coming to the front (`SelectionReaders.cs`) | UI Automation's text pattern: `GetSelection` on the focused element. Edge, Chrome, Word, Notepad and WPF apps answer; many older Win32 apps and some Electron apps do not. Called through COM from the cross-platform build (source-generated COM interfaces). The design's fallback is a simulated Ctrl+C with the clipboard saved and restored; macOS set that aside, and it has costs here too (clipboard history sees the copy; formats other than text may not come back exactly) | Medium; which applications answer needs a survey like step 2's |
| An elevated application | Not a case | An application running as administrator cannot be read or sent keys by a normal one (UIPI). The box then says nothing could be read, and the rectangle takes over, as on macOS | Easy, once known |
| Where it came from | Application name and window title through the Accessibility API | `GetForegroundWindow`, its title, and the executable's description for the application name | Easy |
| The box near the pointer | AppKit's pointer location, turned into Avalonia's pixels (`PointerLocation.cs`) | `GetCursorPos` in physical pixels with per-monitor DPI, which is what Avalonia places windows in. The box may take focus, because a hot key press gives the foreground right to the application that receives it | Easy |
| Focus back to the other application | Activate it by process | `SetForegroundWindow` on the window that was in front; allowed while Mindweave is in front | Easy |
| The item in the menu bar | Avalonia `TrayIcon`, a template image coloured by macOS (`MenuBarIcon.cs`) | The same `TrayIcon`, in the notification area. Windows does not colour a template image: the icon needs a light and a dark drawing, chosen by the taskbar's theme. A left click opens the window and a right click shows the menu, as Windows users expect; macOS shows the menu on any click | Easy |
| Running without a window | Closing the window keeps Mindweave running (§18.3); the Dock icon opens it again | The same lifetime, with the tray instead of the Dock. A hidden window has no taskbar button: the tray item and a second launch (the single-instance pipe) bring it back. §18.3 already says Windows keeps the earlier behaviour until quoting exists there | Easy |
| Permissions | Accessibility and Screen Recording, each explained first | None. The explanation boxes are never shown | Nothing |
| Signing for a lasting permission | One local certificate (D-058) | Not needed | Nothing |
| The rectangle | macOS's own selection, `screencapture -i -o` (owner: "A: macOS's own") | Windows has no command that lets the user drag a rectangle and hands back a file. Two ways: (a) the Snipping Tool's `ms-screenclip:` link, which puts the picture on the clipboard: Mindweave would watch the clipboard, cannot tell Esc from slowness, and would read a picture copied there by chance. (b) Mindweave's own overlay: a picture of all screens taken first, shown dimmed in a borderless window over each screen, and a drag on it. (b) is reliable; its hard part is screens with different scales. A decision for the owner, since D-058 says to reconsider on Windows | Medium |
| Protected content | Comes back as one colour; the blank check refuses it | The same: protected video comes back black, and the same blank check applies | Nothing new |
| Text recognition | Vision through the Objective-C runtime (`ScreenPictures.cs`) | `Windows.Media.Ocr`, built into Windows 10 and 11. Chinese needs the Chinese OCR capability, which Windows installs with the Chinese language; otherwise only the languages present are recognized. It is a WinRT API, which the cross-platform `net10.0` build cannot reach directly: either Infrastructure gains a second target, `net10.0-windows10.0.19041`, with the WinRT projection, or the Windows parts move into a small Windows-only project loaded at start. The build and publish scripts change either way | Medium; mostly build setup |
| Pasting a screenshot in the panel | Avalonia clipboard bitmap | The same API; Windows gives a DIB. Needs one check on the hardware | Easy |
| Start at sign-in (the Settings section) | Login item | A value under the current user's `Run` key | Easy |

### Decisions the owner would make for Windows

1. The default shortcut on Windows (Ctrl+Alt+Q and AltGr layouts).
2. The rectangle: the Snipping Tool through the clipboard, or Mindweave's own overlay.
3. Whether to use the clipboard copy as a fallback when UI Automation gives nothing.

### Order, if it goes ahead

1. The lifetime, tray and shortcut, with text quotes through UI Automation; then a hand test and a survey of which applications answer. This is step 2 on Windows.
2. The rectangle and text recognition, after the owner's choice. This is step 3 on Windows.

Each step's automated tests run on CI's `windows-latest`, as the macOS ones run on macOS. The hand tests need the owner's Windows machine and time.

## Linux, part by part

| Part | X11 | Wayland (the default now) | How hard on Wayland |
| --- | --- | --- | --- |
| Global shortcut | `XGrabKey`: easy | Only through the desktop portal's GlobalShortcuts, where the desktop asks the user to approve the binding. GNOME and KDE have it in recent versions; others do not | Hard, and uneven between desktops |
| Reading the selection | The PRIMARY selection holds the selected text in most applications: easy, and better than macOS | Only the focused application may read the selection or clipboard. AT-SPI accessibility works on both, but few applications answer it well | Hard |
| The box near the pointer | Pointer position and window placement are open: easy | An application cannot learn where the pointer is on the screen, nor place its window at a position | Not possible as designed; the box would appear where the desktop puts it |
| Focus back to the other application | Easy | Prevented unless the other application hands over a token | Hard |
| The item | A tray through StatusNotifierItem, which Avalonia uses. KDE shows it | The same item. Stock GNOME shows none without an extension, so the menu-bar item the design rests on is missing for many users | Hard, for GNOME |
| The rectangle | The desktop portal's interactive screenshot: medium | The same portal, which is the right way on Wayland: it hands back a file | Medium |
| Text recognition | Tesseract, as a system package. Chinese is weaker than Vision's | The same | Medium; packaging |
| Packaging | Not settled ([platforms.md](platforms.md): AppImage or Flatpak) | Under Flatpak, the portals above are the only way out of the sandbox | Part of Linux as a whole |

So on Wayland the core of the design, a shortcut that reads the selection and opens a box at the pointer, does not hold. A Linux version would be a different design: for example, the selection reaching Mindweave through a portal or a desktop's own "share" action, and the panel opening in the middle of the screen.

## What was not checked

- No code was written or run on Windows or Linux for this estimate. The Windows parts come from the platform's documented APIs and the design's §3 table; the Linux parts from the Wayland protocols and the desktop portals as of late 2026.
- Which Windows applications answer UI Automation's text pattern: only a survey on the owner's machine can tell, as step 2's survey did on macOS.
- How `Windows.Media.Ocr` recognizes mixed Chinese and English compared with Vision.
