# NovelEditor — a text editor for a writer

A WPF application (.NET 8) for drafting and finishing a book: a fullscreen mode for
focus, autosave, chapters with automatic numbering, and export to FB2 or to a Word document
(`.docx`).

The interface is available in **English (default)**, **Ukrainian** and **Russian**, and
the language also decides the default chapter title template: `Chapter XXX`,
`Розділ XXX` or `Глава XXX`.

## How to run it

```powershell
dotnet build NovelEditor.sln
dotnet run --project src\NovelEditor
# or the built exe; you can point it straight at the book folder:
src\NovelEditor\bin\Debug\net8.0-windows\NovelEditor.exe "D:\MyBook"
```

There are no NuGet dependencies. Windows only (WPF); `System.Windows.Forms` is used
only for the folder-picker dialog.

## Interface language

Settings → **Language**: English (default), Українська, Русский. The change takes effect
straight away — no restart: window titles, buttons and their tooltips, hints, the status
line, all dialogs, the genre list in the FB2 export, the `--fix` console output and the
summary line of the checks all follow the current language. The choice is stored in
`%APPDATA%\NovelEditor\settings.json` as `language` (`"en"`, `"uk"` or `"ru"`).

Only the English strings live in the source code. Ukrainian and Russian are read at startup
from translation files that sit next to the program, one JSON file per language: `loc\uk.json`
and `loc\ru.json` (in the repository: `src\NovelEditor\loc\`). A file carries the names of the
language, the pair of quotes its auto-replacement uses, and the strings themselves:

```json
{
  "code": "ru",
  "shortName": "Рус.",
  "fullName": "Русский",
  "quotes": { "open": "«", "close": "»" },
  "strings": { "Common.Cancel": "Отмена" }
}
```

Reword a value and restart the program — no recompiling to change the wording. A string a file
does not carry falls back to English; a file that is missing or broken takes that language out
of the list instead of breaking the program. The reader is forgiving: trailing commas and `//`
comments are allowed, empty values are ignored. `fullName` is what the language list shows,
`shortName` appears in its tooltip, and the quote pair is named in the auto-replacement window —
it is what a straight `"` turns into in that language. Adding a fourth language needs a new
value in the program (`AppLanguage` and its code); its wording would still be only a file.

The word counter in the status line and in the chapter list is one form per language —
`Words: 436`, `Слов: 436`, `Слів: 436` — the number does not change the wording.

The default chapter title template follows the language too. A book opened for the first
time gets `Chapter XXX` in English, `Розділ XXX` in Ukrainian, `Глава XXX` in Russian.
Switching language replaces the template only when it is one of these built-in defaults;
a template you wrote yourself (for example `Розділ {n}`) is never touched. Chapter titles
in the chapter list and in the FB2 export are always rendered with the template saved for
that book.

## What it does

**One folder = one book.** The folder is chosen in the settings; when it is opened the
application looks inside and refuses folders that look like several books or that contain
foreign formats. An opened book is marked by the `.novel-editor` folder, and the folder
goes into the list of recently opened ones.

**The text format is chosen in the settings:**

| Format | How it is stored |
| --- | --- |
| plain text | a chapter = its own file `ch001.txt`, `ch002.txt` |
| Markdown, several files | a chapter = its own file `ch001.md`, `ch002.md` |
| Markdown, one file | the whole book in a single `book.md`, chapters separated by `# ch001`, `# ch002` |

**Chapter file names are always canonical** and never depend on the title template. Old
files (`Chapter 001.txt`, `Глава 001.md`, `Розділ 001.md`) are renamed when the folder is
opened: the previous file moves whole into `.novel-editor\trash`, its text is carried over
without loss, and backups stay in `.novel-editor\backups`. A line like `# Prologue` inside
a chapter is text of the chapter, not a separator — only `# ch001` separates chapters (an
old template heading is still recognized while it remains in the file). If a folder
contains `.txt` and `.md` at the same time (or `book.md` together with chapter files), the
program renames nothing and asks you to pick one format — that way no part of the book can
be lost. Old chapter names are recognized whatever the interface language is.

You can see how a folder is brought to canonical names without the window:

```powershell
src\NovelEditor\bin\Debug\net8.0-windows\NovelEditor.exe --fix "D:\MyBook"
```

**The chapter title template** (default `Chapter XXX`; the token is `XXX` or `{n}`) and
the "take the chapter title from the first line of its text" checkbox only affect the
chapter list and the headings in the FB2 export. They do not affect file names or the text
of a chapter in any way: a chapter sits in its file exactly as it was typed.

**Fullscreen mode** (`F11`, `Esc` to leave): a window without frames or panels, filling the
monitor, with the text column in the middle (by default a quarter of the screen width, with
a slider in the settings). Navigation buttons live in the top right corner and appear when
you move the mouse; after 2.2 s of stillness they hide again, and the cursor can be hidden
altogether.

**Autosave is always on** — there is no switch for it, only the pause after the last typed
character can be tuned (4 s by default, checked every 500 ms). The text is also saved
before a chapter change, before inserting and deleting a chapter, when the settings or the
export dialog are opened, and when the window closes. Writing is atomic (a temporary file
plus a replacement), previous versions go to `.novel-editor\backups` (20 kept), deleted
chapters go to `.novel-editor\trash`.

Autosave also keeps **where you stopped**: the active chapter, the caret position, the page
number (in paginated mode) and the scroll position (in the normal mode). This lives in
`.novel-editor\session.json` and is restored when the folder is opened, when the book
format changes and when you come back to a chapter.

**Chapters create themselves:** when you move forward from the last chapter, the next one
is created automatically. The only exception is when the current (last) chapter is empty —
then no new chapter appears, so the book does not collect empty tails.

**Insert chapter** — the `＋` button in the navigation panel or `Ctrl+Enter`: the dialog
offers "Before the current one", "After the current one" or "Cancel". When a chapter is
inserted or deleted, the numbering and file names of all following chapters shift
(`ch003` → `ch004` and back), and the stored positions are rebuilt so the caret and the
page stay where they were.

**Deleting an empty chapter asks nothing** — an empty chapter goes to `.novel-editor\trash`
right away; a chapter with text is deleted with a question.

**Text appearance:** font, size, first-line paragraph indent (in characters), line spacing,
text colour, column width (a share of the screen) and column height (a share of the window
height). All of this is only how the editor looks — none of it is written into the file, and
it never adds tabs or spaces to the text. The font size can be changed on the fly
(`Ctrl+OemPlus` / `Ctrl+OemMinus`). The status line can be hidden.

**Window background:** a background colour, your own picture (png/jpg/bmp/gif/webp) and its
opacity. The default picture is a bamboo grove in the lower right corner: the same colour as
the background but in a darker shade; it is drawn as vector art, so it stays crisp on any
monitor. Your own picture is stretched over the whole window.

**Markup.** `**bold**`, `*italic*`, `***bold and italic at once***` and `#`…`######` headings live
in the file and remain the source of truth. In the editor they are drawn formatted — the bold
words are bold, the italic words are italic, words wrapped in three stars are bold and italic
together, a heading line is bold and bigger — while the `**`, the `*` and the `#`
themselves stay visible in the text, exactly as they are written in the file. Heading sizes step
down from the size of ordinary text: level 1 is only a little bigger than a paragraph, level 2
and level 3 a little less, level 4 is the same size and bold, levels 5 and 6 are smaller than
ordinary text. `Ctrl+B` and `Ctrl+I` put `**` and `*` around the selected words and work on top of
each other: `*word*` plus `Ctrl+B` becomes `***word***`, drawn bold and italic at once, and a
second press only takes away its own layer — `Ctrl+I` over it leaves `**word**` drawn bold,
`Ctrl+B` leaves `*word*` drawn italic. With nothing selected they leave an empty
pair at the cursor. The formatting appears while you type: a line becomes a heading as soon as
its `#` and a space are there. In plain text the markers work too, when the matching setting is
on. The whole feature can be switched off in the settings dialog under **Text appearance**
(**Show markup as formatting**) — then every line is drawn as ordinary text, `Ctrl+B` and
`Ctrl+I` only change how the editor looks and write nothing into the file, and the file itself is
unaffected either way.

**Lists.** A line starting with `- `, `* ` or `+ ` is a bulleted item, a line starting with
`1. ` or `1)` (any number) is a numbered item. Consecutive items of the same kind become one
list in the copied HTML: `<ul>` or `<ol>`, and a numbered list that does not begin at 1 keeps
its first number as `start`. A deeper indent nests a list inside the previous item, and an
indented line without a marker continues that item. A blank line inside a list does not break
it; a paragraph or a heading does. In the editor the list markers stay plain text — only the
words inside `**` or `*` are drawn formatted, and then the markers themselves are still visible
— because the file is the source of truth. A dialogue dash should be the typographic `—`,
not a hyphen followed by a space: the hyphen form starts a list.

**Copying to the clipboard.** For a Markdown book `Ctrl+C` puts both HTML (a fragment with
`<p>`, `<h1>`…`<h6>`, `<ul>`, `<ol>`, `<li>`, `<strong>`, `<em>`) and plain text into the
clipboard, so a formatted piece can be pasted into a web page or an email. For plain text only
the text is copied.

**Auto-replacement** works while you type, the way Google Docs and Microsoft Word do: `-- `
becomes `— `, `...` becomes `…`, `(c)` becomes `©`, a straight `"` becomes a paired quote. The
rules live in the settings dialog under **Auto-replacement**; the "Replacements" button opens a
window built like the chapter list — every rule is one row with a check box, the text you type
and the text it turns into. A rule can be turned off without deleting it, a new one can be
added, and "Defaults" brings the standard set back. In the preview line a space is drawn as `·`,
because in a rule such as `-- ` → `— ` the space is the whole point. An empty right-hand field
is allowed (the typed text is simply removed); a rule with an empty left-hand field is not
saved. The longest "type this" rule wins over a shorter one and the match ignores case, so the
`(c)` rule also catches `(C)`. The hyphen-with-a-space form is deliberately not in the default
rules, because `- ` starts a list; if you want it, add the rule yourself.

Replacement runs only on the paragraph where the cursor stands, and only when you type or
paste: a chapter that is already in the file is not rewritten when the book opens. A straight
quote becomes a pair: `«…»` in the Ukrainian and Russian interface, `“…”` in the English one —
the pair comes from the language (from its translation file, where present), not from a rule,
and the window shows which pair the current language gives. An apostrophe inside a word
(`don't`) becomes `’` rather than opening a quote.

**Paginated mode** (`Ctrl+Alt+P`): visually it is indistinguishable from the normal mode —
the same column and the same editor, only without a scroll bar. The page is exactly the size
of the typing column. When a line (because of a wrap or a new paragraph) no longer fits, the
chapter is saved and typing continues from the top of the next page; the pagination is
recomputed on every text change, on a font change and when the column is resized. Page
numbers ("page 3 of 7 · 24 lines on the page") sit in the common status line; moving between
pages is `Ctrl+Up` / `Ctrl+Down` or the ◀ ▶ buttons; in the normal mode the same keys scroll
the column.

**Export** (one dialog, `Ctrl+E`): choose the format — FB2 or a Word document (`.docx`) — and
fill in the author (given name and family name in two separate fields), the series and the
number of the book in it, the title, the genre and the annotation. The file name is suggested
from the title, and switching the format changes its extension.

In FB2 chapter titles become `<section>` elements, `##` headings and deeper ones become nested
`<section>` elements, `**…**` → `<strong>`, `*…*` → `<emphasis>`, the author goes to
`<first-name>` and `<last-name>`, and the series to `<sequence name="…" number="…">` inside the
description of the book. The genre is used by FB2 only.

A `.docx` is assembled by the program itself, with no extra packages: chapter titles and `#`
headings become the real Word styles `Heading1`…`Heading6` in the same six sizes as in the
editor, the title and the series become `Title` and `Subtitle`, `**…**` and `*…*` become real
bold and italic, paragraphs get the same first-line indent as in the editor, the font and its
size are the ones from the settings, and the author, the title, the series and the annotation
also go into the properties of the file.

The book is assembled in the chapter order stored in `.novel-editor\book.json`. Author, title
and annotation fields are not translated — the text of the book is yours.

**Hotkeys** are configurable in the settings dialog (pick a row, press the combination),
with conflict checking; the "Reset" button restores the defaults.

## Default hotkeys

| Action | Keys |
| --- | --- |
| chapter back / forward | `Ctrl+Left` / `Ctrl+Right` |
| insert chapter | `Ctrl+Enter` |
| delete chapter | `Ctrl+Shift+Delete` |
| chapter list | `Ctrl+G` |
| save | `Ctrl+S` |
| settings | `Ctrl+,` |
| export (FB2 or Word) | `Ctrl+E` |
| fullscreen / leave it | `F11` / `Esc` |
| paginated mode | `Ctrl+Alt+P` |
| page back / forward | `Ctrl+Up` / `Ctrl+Down` |
| bold / italic (markers around the selection) | `Ctrl+B` / `Ctrl+I` |
| font bigger / smaller | `Ctrl++` / `Ctrl+-` |

There is no separate "new chapter" command: a chapter is created by moving `Ctrl+Right` from
the last one, and next to an existing chapter by `Ctrl+Enter`. `Ctrl+Up` / `Ctrl+Down` turn
pages in paginated mode and scroll the column in the normal mode.

## Screenshots

| | |
| --- | --- |
| ![writing mode](docs-screenshots/01-writing-mode.png) | ![navigation panel](docs-screenshots/02-navigation-panel.png) |
| ![fullscreen mode](docs-screenshots/03-fullscreen.png) | ![paginated mode](docs-screenshots/04-paginated.png) |
| ![chapter list](docs-screenshots/05-chapter-list.png) | ![settings](docs-screenshots/06-settings.png) |
| ![insert chapter](docs-screenshots/08-insert-chapter.png) | ![replacement rules](docs-screenshots/09-replacements.png) |

The lower groups of the settings (saving, paginated mode, hotkeys) are in
[docs-screenshots/07-settings-modes.png](docs-screenshots/07-settings-modes.png).

## Where things live

- `%APPDATA%\NovelEditor\settings.json` — global settings (interface language, font and
  column size, colours and background, autosave pause, paginated mode, status line,
  hotkeys, the auto-replacement rules and the last folder with the list of recently opened
  ones).
- `<book folder>\.novel-editor\book.json` — the format of the book, the chapter title
  template, the chapter order, the values used for the export.
- `<book folder>\.novel-editor\session.json` — the active chapter, the caret, the page and
  the scroll position for every chapter.
- `<book folder>\.novel-editor\backups` and `trash` — backups and deleted chapters (in the
  trash the names carry a timestamp: `20261124-011740-Chapter 001.md`).
- `loc\uk.json` and `loc\ru.json` next to the program — the Ukrainian and Russian wording, the
  names of those languages and their quote pairs (in the repository they are in
  `src\NovelEditor\loc\`; the English wording is in the source).
- Interface snapshots from the `--uitype` check: `%TEMP%\novel-editor-shots`.

## Checks

```powershell
# core: plain and Markdown stores, canonical names and file rebuilding, FB2 and docx export,
# HTML for the clipboard, character auto-replacement rules, page breaking, the saved
# position, how markup is drawn in the editor, the translation files
src\NovelEditor\bin\Debug\net8.0-windows\NovelEditor.exe --selftest .selftest

# the interface without a human: the window, chapters, inserting and deleting chapters,
# fullscreen and paginated modes, page overflow, background and column sizes, the navigation
# panel, copying to the clipboard, markup formatting and heading sizes in the editor, reopening
# a book, the dialogs (including the replacements window), window snapshots
src\NovelEditor\bin\Debug\net8.0-windows\NovelEditor.exe --uitype

# what the program would do with a book folder (file names, chapters, warnings)
src\NovelEditor\bin\Debug\net8.0-windows\NovelEditor.exe --fix "D:\MyBook"
```

The checks return a non-zero exit code when something fails and print a summary line such as
`Total: 127 ok, 0 failed` for the core checks and `Total: 72 ok, 0 failed` for the interface
checks. Both checks pin the interface language to the default one, so their result does not
depend on your settings. The interface check restores the global settings file and deletes its
temporary folder. If the output is redirected to a file, read it in PowerShell like this:
`Get-Content .\uitype.log -Encoding Default`.

The language checks make sure all three languages carry the same set of strings, that no
string is empty or left as its own key, that Ukrainian and Russian really are read from
`loc\uk.json` and `loc\ru.json`, that every language has both a short and a full name, that a
damaged translation file leaves the program working in English, that the default chapter
template follows the language, that a custom template survives a language change, that the word
counter has one form per language, and that old chapter names are recognized in any language.
The interface check additionally looks at the language list in the settings dialog (full names,
with the short name and the quote pair in the tooltip) and at the note about quotes in the
auto-replacement window.

The clipboard checks cover paragraphs, headings, inline bold and italic, escaping of `&` and
`<`, both kinds of list (bullets and numbers), nesting, a numbered list starting at 3, a line
that only looks like a list item, that the editor hands the list lines of a chapter to the
converter unchanged, and the byte offsets of the HTML clipboard format.

The auto-replacement checks cover `-- ` → `— `, `--` without a space, `...` → `…`, `(c)`, `(tm)`
and `(r)` in any letter case, a rule switched off, a longer rule beating a shorter one, an empty
right-hand field, list lines left alone, paired quotes in both quote styles taken from the
language, an apostrophe inside
a word, where the cursor ends up after a replacement (inside a paragraph, not at its end), how
bad rules are cleaned out of the list, and that the rules survive the trip through the settings
file — including a settings file written before this feature existed.

The markup checks cover how the editor draws the text: that `**` and `*` stay in the text as
ordinary characters while the words between them are bold or italic, that `***text***` becomes one
piece that is bold and italic at the same time (in the editor and in the exported HTML and FB2),
that `*italic*` inside `**bold**` comes out bold italic, that a heading line keeps
its `#`, is bold and bigger, that the six heading sizes go down in order and that the fifth and
the sixth are smaller than ordinary text, that reading a chapter back gives exactly the file that
was written, and that switching the feature off makes every line ordinary. They also cover the
crash that used to happen when the program started: recomputing the heading sizes changes the
formatting of a paragraph, the editor answers such a change by rewriting that paragraph and adding
or removing a block in the middle of the walk over the paragraphs — the walk now goes over a
snapshot and survives it. In the interface they
also cover `Ctrl+B` and `Ctrl+I` putting the markers around the selection and taking them off
again, one layer over the other (`Ctrl+B` over `*word*` giving `***word***` drawn bold italic,
`Ctrl+I` there taking only the italic layer away), an empty pair of markers appearing at the
cursor when nothing is selected, a heading that
starts being formatted while it is typed, that the file of the chapter still holds the same `**`
and `#` after all of it, that changing font size or colour leaves the text under the cursor
unchanged, and the check box in the settings dialog storing the setting.

## Limits

- Markdown is understood in a simplified way: paragraphs, `**bold**`, `*italic*`, `***both***`,
  `#` headings, bulleted and numbered lists; quotes, footnotes and images are not marked up.
- The heading sizes in the editor are fixed steps from the text size and are only how the screen
  looks: the file keeps the `#` characters and nothing about size.
- A line that begins with a hyphen and a space is a list item. Dialogue marked with a hyphen
  instead of `—` therefore becomes a list in the copied HTML.
- The HTML put into the clipboard is a simple fragment: `<p>`, `<h1>`…`<h6>`, `<ul>`, `<ol>`,
  `<li>`, `<strong>`, `<em>`, without styles or classes.
- Lists are recognized for the clipboard HTML of a Markdown book. In FB2 and in a `.docx` a list
  line is exported as an ordinary paragraph.
- FB2 and `.docx` contain text and styling only, no images.
- The `.docx` is written by hand: only the title, the series, the headings, the paragraph indent,
  bold and italic and the four properties (author, title, series, annotation) are in it. Everything
  else Word fills in with its own defaults — there is no table of contents, no headers or footers
  and no page numbers. Chapters follow one another without a forced page break.
- Paginated mode is for reading and editing on screen; printing on paper is not provided —
  the page is the size of the typing column, not a paper format.
- Auto-replacement touches only the paragraph that holds the cursor at the moment you type or
  paste. Text written earlier stays as it is: there is no command that runs the rules over a
  whole chapter.
