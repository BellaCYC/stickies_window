# Stickies_Window

By Bella (BellaCYC) and Jayraj Nakum (jayraj0x0).

A copy of macOS Stickies for Windows. Small single `.exe`, nothing to install.

## Build

1. Download this repo.
2. Double-click `build.bat`.
3. Run `Stickies_Window.exe`.

Needs Windows 10 or 11 (.NET Framework 4.8 is already built in). Rounded corners (optional) need Windows 11.

## Use

| Action | How |
|---|---|
| Menu | Right-click a note |
| New note | `Ctrl+N` or `Ctrl+T`, the tray icon, or `Alt+Shift+T` from anywhere |
| Reopen the last closed note | `Ctrl+Shift+T` |
| Close note (deletes it) | `Ctrl+W` or the left box. Asks to save first |
| Move | Drag the title bar |
| Resize | Drag any edge |
| Collapse / expand | Double-click the title bar, the far-right box, or `Ctrl+M` |
| Full screen / back to normal size | The full screen box on the title bar, or `F11` |
| Minimize | The minimize box on the title bar, or `Ctrl+Shift+M`. The note goes to the taskbar like any window: click it there or use `Alt+Tab` to bring it back |
| Keep on top | The pin on the title bar, or `Ctrl+Alt+F` |
| Keep this note and the notes snapped to it on top | `Ctrl+Shift+Alt+F` (press again to switch it off) |
| Snap notes together | Drag a note near another one and the edges stick like magnets |
| Move snapped notes together | Hold `Shift` while dragging a title bar |
| Translucent | `Ctrl+Alt+T` |
| Custom color for this note | `Ctrl+Shift+Alt+C` (pick by hex code or RGB) |
| Settings | `Ctrl+,`, or `Alt+`` ` from anywhere |
| Bring all notes to front | `Alt+Shift+F` from anywhere, or click the tray icon |
| Bigger / Smaller text | `Ctrl++` / `Ctrl+-` |
| Fonts / Text color | `Ctrl+Shift+F` / `Ctrl+Shift+C` |
| Align left / center / right | `Ctrl+Q` / `Ctrl+E` / `Ctrl+R` |
| Find / Replace / Find next | `Ctrl+F` / `Ctrl+H` / `Ctrl+G` |
| Open a saved note as a sticky | `Ctrl+O`, or double-click a `.sticky` file |
| Save | `Ctrl+S` (asks where only the first time) |
| Save As | `Ctrl+Shift+S` |
| Print | `Ctrl+P` |
| Images | Paste, or drag an image file onto a note |
| Notes overview (all notes as a stack of cards) | `Ctrl+Shift+O`, `Alt+Shift+O` from anywhere, or the tray menu |
| Pen / highlighter on the note | `Ctrl+Shift+P` (see below) |
| Link an image to a website | Click the image, then `Ctrl+K` |
| Code block | Type ```` ``` ```` (or ```` ```python ````) then `Enter` or `Space` |
| Screenshot to a note (keeps the source) | `Alt+Shift+S` from anywhere |
| Quit | Right-click the tray icon > Quit Stickies_Window |

### Formatting shortcuts

All of these can be changed in Settings > Formatting. Press a shortcut again to undo it.

| Format | Shortcut |
|---|---|
| Bold / Italic / Underline | `Ctrl+B` / `Ctrl+I` / `Ctrl+U` |
| Strikethrough | `Ctrl+J` |
| Highlight | `Ctrl+Shift+H` |
| Task list: add / remove a checkbox | `Ctrl+Shift+X` |
| Task list: check / uncheck | `Ctrl+Enter`, or click the checkbox |

- **Task list:** checking a task strikes through the text after the box and unchecking removes it, as one undo step (the strikethrough can be turned off in Settings).
- **Links:** just type or paste a web address and it becomes clickable on its own.
- **Highlight:** by default the color adapts to the note color and its text color, so it always shows up and the text stays readable. You can choose a highlight color for each note color in Settings > Colors (the "Hl" button).

## Notes overview (the island)

Like StillLife's island: a tiny dark tab hangs from the **top middle edge of the screen**.

- Point at it: it grows into a small dark pill with a dot for each note and the count.
- Stay a moment or click: it opens into a small frosted-glass plate with every note as a card (newest first).
- Type to search (Chinese too), `Up` / `Down`, `Enter` or a click opens the note.
- Close it any time: move the mouse away, press `Esc`, click the x, or click anywhere else.
- `Ctrl+Shift+O` in a note, `Alt+Shift+O` from anywhere, or the tray menu open it directly.
- Right-click the island to hide it; tray menu > Show Island brings it back.

## Drawing on a note

`Ctrl+Shift+P` turns the note into a page you can draw on, right over the text. Drawings scroll with the text and are saved with the note.

| Key | Does |
|---|---|
| `P` | Pen |
| `H` | Highlighter (see-through, wide) |
| `E` | Eraser (drag over a line to remove it) |
| `C` | Next color |
| `Ctrl+Z` | Undo the last line or erase |
| `Shift+Delete` | Clear the whole drawing |
| `Esc` or `Ctrl+Shift+P` | Done: back to typing |

## Image links

- **Double-click** an image (or click it and press `Ctrl+K`) to add or change its link. **One click** on a linked image opens the link; the cursor turns into a hand over it. Leave the address empty to remove the link.
- An image copied from Chrome or Edge ("Copy image") and pasted with `Ctrl+V` gets the page it came from as its link automatically.
- How it works: the link is not stored in the text (the text engine has nowhere to keep it). The picture's data is fingerprinted, and the fingerprint is linked to the address in `notes.xml`. So the link follows the picture when you move it, cut and paste it, or copy it into another note. (Links are not included in `.sticky` / `.rtf` exports.)

## Code blocks

- Type ```` ``` ```` at the start of a line and press `Enter` or `Space`: a code block starts, labeled `auto`, and it guesses the language from what you type.
- It looks like Notion's dark code block: a dark rounded box tinted by the note's color (so it feels see-through), a soft border, the language in small gray letters at the top right, and One Dark syntax colors.
- Type ```` ```python ```` (or `js`, `ts`, `java`, `c#`, `cpp`, `html`, `css`, `sql`, `bash`, `json`) to choose the language. Type a different language on the label line any time to change it.
- Inside a block, `Enter` keeps the indent. To leave the block, type ```` ``` ```` on its own line and press `Enter`, or press `Enter` on two empty lines.
- Colors appear a moment after you stop typing. Starting or leaving a block is a single `Ctrl+Z`.

## Typing languages

Chinese and other input methods (IME) work in notes. To lock notes to English, use Settings > Text > "English only".

## Changing the font or size

Change the default font or size in Settings > Text and every note follows: the main text of each note (its most common size) gets the new size, and text in the old default font gets the new font. Headings you sized yourself, code blocks and checkboxes stay as they are. `Ctrl++` / `Ctrl+-` also work on a selection with mixed sizes.

## Screenshot to a note

`Alt+Shift+S` from anywhere (or the tray menu), like the Samsung screenshot: the screen freezes, drag over what you want (`Enter` takes the whole screen, `Esc` cancels). A new note opens with the picture and where it came from: the window title and app, and for Chrome, Edge, Brave or Firefox the web address. Point at the picture and the cursor becomes a hand; click it to open that page again (or the app). The screenshot is also copied to the clipboard.

## Look

- **Corners:** sharp 90-degree corners by default, like macOS Stickies, with a solid 2 pixel black border. Switch to rounded in Settings > Window: rounded notes have no border and use the soft Windows shadow instead (rounded corners need Windows 11).
- **Title bar:** a full-width strip across the top of the active note. Its shade and icons adapt to the note color and text color (lighter on dark notes, darker on light notes). When you click away it disappears, and comes back when you click the note again. Close is on the left. On the right, from left to right: pin (keep this note on top of other windows), minimize, full screen, and collapse / expand. Icons show on the buttons when you hover the bar (can be turned off in Settings).
- **Scrollbar:** a thin macOS-style overlay scrollbar. It is just a rounded translucent thumb, fades in when you scroll or move the mouse near the right edge, and fades out when you stop. Drag it, or click next to it to jump.
- **Text cursor:** thin, rounded, same color as the text, blinking half a second on and off, like macOS. Can be switched back to the normal Windows cursor in Settings > Text.
- **Snapping:** notes stick to each other's edges when you drag them close. Can be turned off in Settings > Window. Hold `Shift` while dragging to move every note that is snapped together as one group.

## Colors

18 slots: 6 built-in and 12 of your own (they start empty). The built-in colors:

| Name | Color | Text |
|---|---|---|
| Torinoko 鳥の子 (yellow) | `#F2E6B3` | black |
| Sakura-nezumi 桜鼠 (pink) | `#E3D0CC` | black |
| Gin-nezumi 銀鼠 (gray) | `#BFBEBD` | black |
| Kinari 生成り (beige) | `#D8D3C9` | black |
| Kamenozoki 甕覗 (blue) | `#BECBD3` | black |
| Yanagi-nezumi 柳鼠 (green) | `#A9B4A1` | black |

A muted Morandi palette named after Japanese traditional colors: torinoko is eggshell paper, sakura-nezumi is "cherry-blossom mouse gray", gin-nezumi is silver gray, kinari is unbleached cloth, kamenozoki means "a peek into the indigo jar" (the palest indigo dye), and yanagi-nezumi is willow gray.

- **Your own colors:** in Settings > Colors, click a square and enter a hex code (`#FEF49C`) or RGB values.
- **Names:** every color's name can be changed (type in the box under its square), so a color called "Yellow" can be turned into whatever it really is. The names show up in the right-click Color menu and in Settings.
- **Disable:** a disabled color is skipped when cycling and hidden from the Color menu.
- **Start with my color:** if the color picked for "Start with my color, then cycle" is disabled, new notes start with the first enabled color instead and cycle from there.
- **Highlight color per note color:** the "Hl" button under each color sets the highlight color used on notes of that color. Left alone it stays on Auto, which picks a highlight that suits that note color and its text color.
- **Text color per note color:** the "Aa" button under each color sets the text color used on notes of that color. It is applied when a note gets that color (new notes, or when you change a note's color from the right-click menu), and notes that already have that color switch over when you save the setting. Words you colored yourself keep their color. Everything else uses pure black (`#000000`) by default.

## Settings

Open with `Ctrl+,`, the tray menu, or `Alt+`` ` from anywhere.

- **New notes:** color mode (cycle / random / always the same / start with my color, then cycle) and where on screen new notes open (9 positions).
- **Colors:** edit, add, name and disable colors, and set the text color for each.
- **Text:** default font, size, style and color for new notes, and the text cursor.
- **Formatting:** change any formatting shortcut, and whether checked tasks get a strikethrough.
- **Window:** sharp or rounded corners, title bar icons, snapping notes together.
- **General:** start with Windows, the shortcuts that work from anywhere (new note `Alt+Shift+T`, Settings `Alt+`` `, and bring all to front `Alt+Shift+F`), and the notes folder. The notes overview shortcut `Alt+Shift+O` also works from anywhere (it can't be changed yet).

**How a fresh install starts:** font Consolas 17.25 pt, new notes open in the center of the screen, and the new-note color mode is "Start with my color, then cycle" (Yellow first, then the rest in order).

**Reset to defaults:** every tab of Settings has a "Reset to defaults" button, and there is a "Reset all to defaults" button at the bottom. They put the settings back to how they were on the very first start (colors and their names, text and highlight colors, fonts, shortcuts, window options, the notes folder, and so on). Nothing is applied until you press OK, so Cancel undoes a reset.

On the Colors tab, "Reset to defaults" only resets the 6 built-in colors (and their names, text and highlight colors) and leaves your custom colors alone. The "Empty All Custom Slots" button next to it clears the 12 custom colors. The bottom "Reset all to defaults" button does both.

## Saving and opening

Your notes are saved automatically as you type (see below), so you never lose one. On top of that, a note can be saved to a file of your choice:

- `Ctrl+S` saves the note to its file. The first time it asks where; after that it just saves, with no questions.
- `Ctrl+Shift+S` (Save As) always asks where, so you can save a copy or move the note's file.
- Once a note has a file, every change you make is saved to that file automatically too. Closing such a note never asks you to save, because the file is already up to date.
- A note that has never been saved to a file asks before it is closed, since closing a note removes it.
- Save as `.sticky` to keep everything: the text and formatting, plus the note's position, size, color and settings. Opening a `.sticky` file (`Ctrl+O`, or double-click it in Explorer) brings the note back just where and how it was written. `.rtf` and `.txt` work too (text only).

## Start with Windows

Settings > General > "Start Stickies_Window when I sign in to Windows".

## Where notes are saved automatically

On first launch the app asks which folder to use (default `%AppData%\Stickies_Window\`). In that folder: one `.rtf` file per note, plus `notes.xml` for position, size, color and settings, and `notes.xml.bak` (the previous version). Saved automatically, using temp files so a crash can't corrupt a note. If saving fails you get a tray warning.

Change the folder any time in Settings (notes are copied, the old ones are left in place), or open it from the tray menu. The folder choice and the global shortcuts are stored per computer in `%AppData%\Stickies_Window\config.xml`.
