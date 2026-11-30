# Stickies_Window — handoff notes

For whoever continues this project. Last updated 2026-11-30.

## What it is

A macOS-Stickies-style sticky note app for Windows. C# WinForms on .NET Framework 4.8, one small `.exe`.
Original by Bella (BellaCYC); big rebuild by Jayraj Nakum (jayraj0x0); later features added with Claude.

- Repo: https://github.com/BellaCYC/stickies_window (Jayraj's own fork: https://github.com/jayraj0x0/stickies_window)
- Build: double-click `build.bat`. It closes any running copy, then compiles `src\*.cs` with the `csc.exe` that ships
  with Windows. **Only C# 5 syntax works** (no `$"..."`, no `?.`, no `=>` properties, no `nameof`).
- Notes and settings live in `%AppData%\Stickies_Window\` (`notes.xml`, one `.rtf` per note, `config.xml`, `log.txt`, `error.txt`).

## Files

| File | What's in it |
|---|---|
| `Program.cs` | Startup, single instance, tray, saving, global shortcuts, top-edge trigger for the overview, `NewScreenshotNote` |
| `NoteForm.cs` | The note window, the text box (`NoteText`: custom caret, click/paint hooks, IME `Composing` flag), title bar, scrollbar |
| `NoteMenu.cs` | Right-click menu and all in-note shortcuts (`HandleKey`) |
| `NoteData.cs` | Saved data (`NoteData`, `StoreData`, `AppConfig`), the color palette (Japanese names) |
| `Formatting.cs` | Bold/italic/strike/highlight/task list, the shortcut table (`FormatActions`) |
| `CodeBlocks.cs` | ```` ``` ```` code blocks: start/exit, language guess, syntax colors, box painting |
| `ImageLinks.cs` | Links on pictures (Ctrl+K, web paste, click to open, hand cursor), `InputBox` |
| `Ink.cs` | Ctrl+Shift+P pen / highlighter overlay (layered window over the text) |
| `Overview.cs` | The glass Notes Overview (layered window + Windows acrylic, custom drawn) |
| `Screenshot.cs` | Alt+Shift+S capture, source detection (UI Automation for browser URLs) |
| `Fonts.cs` | Settings font/size change applied to existing notes |
| `Saving.cs`, `StickyFile.cs` | Save / Save As / Open, `.sticky` files, start with Windows |
| `SettingsForm.cs` | Settings window |

## Status of the latest requests

| Request | Status |
|---|---|
| Japanese color names, Pink/Blue fix | Done, tested |
| Chinese input | **Fixed and tested** (typed 我 with Bopomofo). Cause: background work (autosave, code coloring, custom caret) touched the text box mid-composition. Now everything waits while `NoteText.Composing` is true. |
| Font size from Settings reaching existing notes | Done, **not tested** |
| Notes overview = the island | Done, tested. StillLife-style: tiny dark tab flush to the top edge -> dark glance pill on hover -> small 96% glass plate (no blur, so corners stay round). Folds on mouse leave / Esc / x / click elsewhere. Right-click hides it; Tray > Show Island. |
| Code block, Notion dark style | Done, tested (dark box tinted by the note color, rounded, One Dark colors) |
| Screenshot to note with source | Capture + source detection work (URL was read from Chrome). Pictures are found through the text box's own object list (IRichEditOle). One click opens the link (after the double-click time), double-click edits it, hand cursor on hover. **Needs a real-user test.** |
| Pen / highlighter (Ctrl+Shift+P) | Done, tested |
| Image links (Ctrl+K) | Done, tested only through the screenshot path |

## Things to know / known issues

- **Code blocks are detected by a dark background color** (`IsCodeBackRef`: luminance < 0.06). Don't use a near-black highlight.
- Image links are stored two ways: a fingerprint of the picture data (`StoreData.ImageLinks`) and a per-note backup by picture order (`NoteData.ImageUrls`).
- The island is a layered window drawn by hand (`UpdateLayeredWindow`), polled every 15 ms for the cursor. Acrylic blur is switched off on purpose: it ignores the rounded shape.
- Remote-control testing tools send phantom mouse drags while the screenshot overlay is open; test the screenshot drag by hand.
- Global shortcuts: Alt+Shift+T new note, Alt+` settings, Alt+Shift+F bring to front, Alt+Shift+O overview, Alt+Shift+S screenshot. Only the first three can be changed in Settings.
- When editing files, keep non-ASCII characters out of the `.cs` files (use `\uXXXX` escapes) — the Windows compiler may read files with the system code page.

## Ideas not done yet

- Settings UI for the overview/screenshot shortcuts and the top-edge trigger (on/off).
- Rounded corners on the overview via Windows 11 DWM instead of a window region (smoother edge).
- Including image links and drawings in `.sticky` exports.
