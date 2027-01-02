# UI/UX record

This record belongs to the [UI/UX roadmap](ui-ux-roadmap.md). It says what was changed for each of the 13 findings, how it was checked, and what is still open.

**State** — All 13 findings are fixed and covered by automated tests. The program was also used as a whole: on Windows Server 2025 with a screen reader and at three scalings, and on emulated phones with Android 11 and 16. That brought up faults that no test of the shared code could show. They are fixed too, and [listed below](#more-defects-found-on-the-way). Open are the judgment of a person who works with a screen reader, a phone in the hand, and the review by a second person. The [open checks](#open-checks) say what to do. Until then the roadmap stays open.

## How it was checked

| | |
|---|---|
| Baseline | `12735e5`, built in Release: no warnings, 393 tests, all passed |
| Candidate | The branch that contains this file, built in Release: no warnings, 1130 tests. 1129 run on Windows and 1108 on Linux, all passed. Linux leaves out 21 that need the real window, and one test runs on request. The [CI run](https://github.com/Broiler-Platform/Broiler.Cells/actions/runs/53230552911) also builds all hosts |
| Interface | The complete shared application, laid out and painted by the toolkit's software renderer at 1000 × 400 and eight other sizes, down to 667 × 267 |
| Input | Keys and clicks through the adapter that the Windows host uses. A key arrives by number, is followed by its character, and is released |
| Windows | The real program on Windows Server 2025, build 26100, in every CI run. `NativeWindowTests` sends it what the title bar and the keyboard send, and reads it through UI Automation like a screen reader |
| Screen reader | NVDA 2026.3.3 on the same system, with real key presses. This is [what it said](ui-ux-evidence/screen-reader.txt) |
| Scaling | The running program at 100%, 125%, 150% and back, with an open panel and an open question. Windows sends the same message when a window moves to a monitor with another scaling |
| Android | The package on emulated phones with Android 16 and Android 11, used by touch, with the on-screen keyboard, and with the keys of an attached one |
| Random use | `RandomUseTests` presses, types and clicks 15,000 times at random. Nothing may crash, the focus stays visible, undo and redo lead back exactly, and files lose nothing without a note. It runs on request |
| Browser | The published WebAssembly build in Chromium |
| Linux | The program on a virtual X11 display with Mesa |

The pictures *before* and *after* show the same steps at 1000 × 400 and 100% scaling, with the font of a Linux container. The pictures from Windows and Android show the real program.

Two tools in the test project are behind this. `CellsStage` starts the whole application without a window, on every system. `NativeStage` starts the real program and needs Windows, where it opens windows for about twenty seconds. Both run with `dotnet test --solution Broiler.Cells.Tests.slnx -c Release`. The scripts for the screen reader, the scaling and the phones ran in the CI of this branch and were removed afterwards. They are in its history, in `.github/ui-checks` at commit `35edd4a`.

To make sure that the tests notice the original problems, each of the 13 findings was put back on purpose, one at a time. The tests failed every time. So they did for the faults of the real window on Windows.

## Findings

| ID | What changed | Tests | Pictures |
|---|---|---|---|
| 01 Exit loses edits | New, Open, Close, Exit and the close request of the window share `LeaveDocument`. It finishes typing, settles open panels, and offers Save, Discard and Cancel. A guard answers `WM_CLOSE` before the window destroys itself, and signing out of Windows waits as well | `DocumentCloseTests`, `NativeWindowTests` | [after](ui-ux-evidence/after/exit-question.png), [Windows](ui-ux-evidence/windows/question.png), [Android](ui-ux-evidence/android/question.png) |
| 02 Validation edits a hidden sheet | Every editor is bound to its worksheet and checks it again before a change. It closes when the worksheet goes away, and asks first if it has entries | `PanelScopeTests` | |
| 03 Rules reach outside the range | `CellRanges.Subtract` cuts the edited rectangle out of each rule. Order, settings and separate ranges stay. Duplicates and color scales explain the effect first | `CellRangesTests`, `DataValidationTests`, `ConditionalFormattingTests`, `PanelScopeTests` | |
| 04 CSV omits work | `FormatOmissions` compares the workbook with the format before writing. A partial file is an export and never counts as saved | `SaveSafetyTests`, `FormatOmissionsTests`, `FileRoundTripTests` | [before](ui-ux-evidence/before/csv-save.png), [after](ui-ux-evidence/after/csv-save.png) |
| 05 Sort and Filter are invisible | One frame draws the surface first and the controls last. Before, the surface was painted over them | `PanelPaintingTests`, `DataToolWorkflowTests` | [before](ui-ux-evidence/before/sort.png), [after](ui-ux-evidence/after/sort.png), [filter before](ui-ux-evidence/before/filter.png), [filter after](ui-ux-evidence/after/filter.png) |
| 06 Validation footer off-screen | The body of a panel scrolls and its actions stay. Panels stay between the menu and the lower edge at every size | `PanelLayoutTests` | [before](ui-ux-evidence/before/validation.png), [after](ui-ux-evidence/after/validation.png), [Windows](ui-ux-evidence/windows/validation.png), [at 150%](ui-ux-evidence/windows/scaling-150.png), [Android](ui-ux-evidence/android/validation.png), [small phone](ui-ux-evidence/android/small-phone.png) |
| 07 Quantities total zero | One example for all hosts, `CellsSample`, with numbers in B2 and B3 | `EntryAndSearchTests` | [before](ui-ux-evidence/before/sum.png), [after](ui-ux-evidence/after/sum.png) |
| 08 No Undo and Redo | `WorkbookHistory` with menu, toolbar and keys | `WorkbookHistoryTests`, `UndoCommandTests` | |
| 09 Wrong focused field | A menu gives the focus back after its command ran. The view now keeps it in the panel that was opened, and never leaves it on something hidden. Dialogs answer UI Automation too, and menus and lists say which entry is highlighted | `WorkspaceTests`, `DataToolWorkflowTests`, `NativeWindowTests` | [speech log](ui-ux-evidence/screen-reader.txt) |
| 10 Formula mode is hidden | Lists for the entry mode and the format, *Calculate as formula* for a typed expression, and one draft for the cell and the formula bar | `EntryAndSearchTests`, `ToolbarAndEditLineTests` | |
| 11 Find reports 0 of 1 | Listing, counting and moving use the same worksheet identity | `EntryAndSearchTests`, `FindAndReplaceTests`, `NativeWindowTests` | [before](ui-ux-evidence/before/find-navigated.png), [after](ui-ux-evidence/after/find-navigated.png), [Windows](ui-ux-evidence/windows/find.png) |
| 12 Equal To is missing | The menu and the panel read one table, `RuleChoices`. The rule is always shown and named | `EntryAndSearchTests` | [before](ui-ux-evidence/before/equal-to.png), [after](ui-ux-evidence/after/equal-to.png) |
| 13 Clipped status, little room | The footer shows the selection and gives the message the rest. *More* opens it in full. Failures stay until they are closed | `WorkspaceTests` | [before](ui-ux-evidence/before/startup.png), [after](ui-ux-evidence/after/startup.png), [message](ui-ux-evidence/after/message.png), [toolbar](ui-ux-evidence/after/overflow.png), Windows at [1000](ui-ux-evidence/windows/start.png), [690](ui-ux-evidence/windows/width-690.png) and [300 high](ui-ux-evidence/windows/height-300.png) |

These commits belong to the findings:

| Commit | What it does | Findings |
|---|---|---|
| [`6e772e6`](https://github.com/Broiler-Platform/Broiler.Cells/commit/6e772e6) | Rules, history, revision and omissions in the model | 01, 03, 04, 08 |
| [`76b5da6`](https://github.com/Broiler-Platform/Broiler.Cells/commit/76b5da6) | One draft for the cell and the formula bar | 01, 10 |
| [`ad04d45`](https://github.com/Broiler-Platform/Broiler.Cells/commit/ad04d45) | The shared interface | All but 03 |
| [`ac1ee1c`](https://github.com/Broiler-Platform/Broiler.Cells/commit/ac1ee1c) | Every host asks before it closes | 01 |
| [`429f1bf`](https://github.com/Broiler-Platform/Broiler.Cells/commit/429f1bf), [`dbc2a31`](https://github.com/Broiler-Platform/Broiler.Cells/commit/dbc2a31) | Names everything that a file leaves out | 04 |
| [`131273a`](https://github.com/Broiler-Platform/Broiler.Cells/commit/131273a) | Keeps the focus visible | 09 |
| [`f3117e4`](https://github.com/Broiler-Platform/Broiler.Cells/commit/f3117e4), [`0d90c6e`](https://github.com/Broiler-Platform/Broiler.Cells/commit/0d90c6e), [`731ccba`](https://github.com/Broiler-Platform/Broiler.Cells/commit/731ccba), [`0818b5d`](https://github.com/Broiler-Platform/Broiler.Cells/commit/0818b5d) | The real windows on Windows, and what a screen reader hears | 01, 09 |
| [`f760060`](https://github.com/Broiler-Platform/Broiler.Cells/commit/f760060), [`7975e33`](https://github.com/Broiler-Platform/Broiler.Cells/commit/7975e33) | Very low windows | 06, 13 |

These existing tests were changed on purpose:

- `SheetModel_DataValidations_Management_And_Events` removed a whole rule for one cell, and `CellStylingAndDimensionsSurviveEditing` expected a formatted number without its format. Both described the faulty behavior.
- `MenuBarHasExpectedStructureAndItems` starts the Edit menu with Undo and Redo.
- `NewDocumentDropsOldWorkbookAndPagingKeepsSelectedTabVisible` marks its worksheets as saved before it drops them.
- `CellsApp_HelpAbout_Command_Shows_Dialog` looks for the dialog itself, because the focus is on its OK button now.
- `ControlsAndToolbarHaveTooltips` expects no tooltip on the sheet, where it covered cells and worksheet tabs.
- `FormatCommandOpensAppearanceControlsAndAppliesFill` expects border choices called *Width 2* and *Line style Dashed* instead of *2* and *Dashed*.

## Decisions

- **Leaving** — Typing is finished before the question. A value that is refused keeps the editor open and nothing is asked. After Cancel the text is in its cell and can be undone. Every open window is settled, and a workbook that is open in two windows is asked about once.
- **Dialogs on Windows** — Questions, the file dialog, colors, appearance and About are windows of their own there. They take the keyboard at once, block the window behind them, have its scaling and stay on its monitor.
- **Outcomes of a save** — Saved, exported, canceled or failed. Only *saved* changes the path, the title and the saved revision. The revision is noted when writing starts, so an edit made meanwhile stays unsaved. A second write waits for the first.
- **Panels are modeless** — The sheet stays usable next to them. One editor is open at a time, and Find stays open beside it because it is used for moving around. Questions, the file dialog, printing and the appearance dialog are modal.
- **Undo while typing** — The text box has its own undo. Ctrl+Z reaches the workbook when nothing is being typed and no other text field has the focus.
- **Focus** — F6 and Shift+F6 move between menu, toolbar, formula bar, formats, sheet, tabs, footer and an open panel. Tab moves through cells in the sheet and through controls elsewhere. The toolbar is one stop, and the arrow keys move along it. Escape returns to the sheet.
- **Low windows** — When there is no room for the column headers and two rows, the formats give way first, then the worksheet bar with the footer, then the menu with the toolbar. A part with the focus stays. This is the situation above the keyboard of a phone. A window on Windows cannot become smaller than 640 × 300.
- **Links** — Only web addresses, mail addresses and places in the workbook are accepted, because no format keeps others. Nothing else leaves the application either.
- **New workbooks** — File > New keeps its blank 10 × 10 sheet. Added worksheets have 100 × 100 cells, as before.

## Measurements

**Rows that are completely visible**, without the column headers and the scrollbar:

| Window | Before | After |
|---|---:|---:|
| 1000 × 400 | 5.9 | 7.0 |
| 1000 × 700 | 16.6 | 17.7 |
| 1920 × 1000 | 27.4 | 28.4 |
| 900 × 400 and 761 × 400 | 5.9 | 5.9 |
| 759 × 400 and 701 × 400 | 4.8 | 5.9 |
| 699 × 400 and 640 × 400 | 3.6 | 5.9 |
| 390 × 640, touch layout | 11.9 | 13.0 |

The gain comes from two places. From 940 pixels on, the formula bar and the formats share a line. Below 760 pixels the worksheet bar keeps one line, and its actions move into a menu.

**Steps for common tasks:**

| Task | Before | After |
|---|---|---|
| Choose Formula entry | 6 clicks through all modes | 2 clicks in a list |
| Choose the Scientific format | 9 clicks through all presets | 2 clicks in a list |
| Rename a worksheet | Click the field, type, click Rename | Double-click the tab, type, Enter |
| Remove a worksheet | 2 clicks, no way back | 2 clicks, Undo brings it back |
| Take back a sort | Not possible | Ctrl+Z |
| Leave the sheet by keyboard | Not possible | F6 |

**History.** A full 100 × 100 sheet, one operation each:

| Operation | Time | Memory per cell |
|---|---:|---:|
| Paste | 43 ms | 559 bytes |
| Sort | 13.6 ms | 528 bytes |
| Format | 25 ms | 496 bytes |
| Replace all | 28 ms | 559 bytes |
| Undo a paste | 1.2 ms | |
| Redo a paste | 0.9 ms | |

A thousand single edits take 0.7 MB. The limit is 100 operations or 200,000 remembered cells, whichever comes first. That is about 110 MB at most, or 20 operations on a full sheet. When the saved state drops out of the history, the workbook counts as modified until it is saved again.

## Formats

`FileRoundTripTests` saves and reopens about 160 things that the interface can create, in every format. What does not come back has to be named before saving.

| Format | What is left out | What Cells does |
|---|---|---|
| XLSX | Exact border widths, which become the nearest preset | Nothing to decide |
| ODS | Number formats with several parts, times or exponents, such as Currency, Time and Scientific | The writer refuses them, so XLSX is offered |
| ODS | The conditions of custom validations, and of those with *at least* or *at most* | Asks first |
| ODS | Font, alignment and number format of empty cells, transparency, sizes and row groups after the last entry, the blank choice of a filter | Mentions it after saving |
| XLS | Notes, links, merged cells, panes, filters, rules, most formulas and free colors | The writer refuses the workbook, so XLSX is offered |
| CSV, TSV | Everything except the text of one worksheet | Asks first. Layout is mentioned after saving |
| HTML, Markdown, PDF | | These are exports and never count as saved |

## Limits of the toolkit

These come from Broiler packages, which are therefore the place to fix them. Cells works around them or lives with them.

| Package | Limit | In Cells |
|---|---|---|
| `Broiler.Graphics.Windows` | `Direct2DWindow` destroys its window on `WM_CLOSE` and cannot be asked to wait | `CellsWindowCloseGuard`, as in Broiler Writer |
| `Broiler.Graphics.Windows` | Creates windows for the scaling at the start, and leaves the keyboard with the frame, which does not use it | `CellsHostWindow` places itself again and hands the keyboard on |
| `Broiler.Hosting.Windows` | Enforces a height of 480 unless told otherwise, which is more than a new window of Cells has | `CellsWindow` asks for 300 |
| `Broiler.Graphics.Linux.OpenGL` | `IsCloseRequested` stays true for good | The question is asked once. After Cancel the footer names File > Exit |
| `Broiler.UI.Menu.Standard` | Gives the focus back after the command ran, does not paint shortcuts, does not show that it has the focus, takes Escape while it is closed, and ignores Alt with a letter | The view keeps the focus and marks the menu. Toolbar tips and labels show the shortcuts |
| `Broiler.UI.Menu.Standard`, `Broiler.UI.ComboBox.Standard` | Tell a screen reader nothing about the highlighted entry | `HighlightSpeech` announces it |
| `Broiler.UI.Toolbar.Standard` | Hidden buttons show an icon only | The view draws the label and the shortcut |
| `Broiler.UI.ComboBox.Standard` | The list does not scroll and reports no value to UI Automation | Lines get lower in small windows, the choice is part of the name, and Sort lists at most 24 columns |
| `Broiler.UI.Edit.Standard` | Reports Enter without Shift | Find notes whether Shift is down |
| `Broiler.UI.FileDialog.Standard` | Replaces files without asking, drops the folder of a typed path, and has no names for its lists and the file name | Cells asks before replacing, and `DialogNames` adds the names. The folder has to be chosen in the dialog |
| `Broiler.UI.Label.Standard` | Does not say that it is enabled, so a screen reader calls a label unavailable when it is read on its own | The keyboard never stops at labels |
| `Broiler.Documents.Ods` | Refuses many number formats, and reads *at least* and *at most* in a validation as *equal to* | `FormatOmissions` names both before saving |
| `Broiler.Hosting.Linux`, `Broiler.Hosting.Android` | Keys keep the number of their system | `CellsApp` gives them the number that the controls expect |
| `Broiler.Input.Text.Android`, `Broiler.Hosting.Android` | Lose a word that the on-screen keyboard only marked for correction, tell it a wrong cursor position, and fail when it disconnects after the window is closed | `CellsKeyboardView` talks to the keyboard instead |
| `Broiler.Hosting.Android` | Does not combine an accent with the next letter on an attached keyboard, and lets the on-screen keyboard see every key first | `CellsKeyboardView` combines them, and gives keys to the application while no text box is active |
| `Broiler.Hosting.Android` | Leaves no room for the keyboard on Android 15 and later, and draws only once after a change of size, which Android can drop | `CellsInsetLayout`, and a second frame |
| `Broiler.Hosting.Android` | Offers nothing to screen readers, so TalkBack finds an empty window | Not solved |
| `Broiler.UI.Standard` | Tab is left to the application | `CellsKeys` and `MoveFocusInDialog` |

## More defects found on the way

Found by using the real program, and fixed:

- On Windows, the keyboard did nothing in the question about unsaved work, in the file dialog and in every other dialog until someone clicked into it. The window behind still took the keyboard.
- The answer *Discard* could end the program on Windows with an error, because the window was destroyed while it was being drawn. The close button opened a question that was not drawn until the next input.
- A screen reader found nothing in dialogs but their title, called every panel unavailable, and was silent in menus and open lists. Back in the sheet, it did not say which cell is active.
- On a monitor with another scaling, dialogs had the wrong size. At 150% the question had buttons but no text. [Now it has both](ui-ux-evidence/windows/scaling-150-question.png).
- The window on Windows grew on the first resize and after minimizing. On a small laptop with 150% scaling, the worksheet tabs and the footer were below the screen then.
- Signing out of Windows ended the program without a question.
- On Android 16, Back left the application at once, with an open panel and unsaved work. On every version, a change of the font size or the language in the system, or a new keyboard, started it again with the example.
- On Android, Enter on the on-screen keyboard did nothing, and the keyboard covered the lower part of the window. [Now everything ends above it](ui-ux-evidence/android/keyboard.png).
- On Android 11, changing the text of a cell could delete it. Adding an "s" to *Paper* emptied the cell.
- After the keyboard had disappeared or the phone was turned, the old picture stayed until the next touch. Closing the application could end in an error message.
- In landscape, the keyboard of a phone left no cell visible, and the bars lay on top of each other. [Now the cells come first](ui-ux-evidence/android/landscape.png).
- The dialog for printing was called *Save As*, and typing in a save dialog put the new name in front of the suggested one. [Now typing replaces it](ui-ux-evidence/windows/save-as.png). Escape did nothing in the closed menu.

Found in the shared code, and fixed:

- The formula bar wrote its old text back over cells that a sort or Replace All had just changed.
- In opened workbooks, cleared cells came back on save. So did removed notes and links, wrapped text, and hidden or grouped rows.
- Sorting turned numbers into text and left links behind. Replace All could destroy formulas.
- Column widths and row heights were shared between worksheets and not saved. After hiding or grouping a column, the others came back narrower.
- XLSX files lost links to places without a worksheet name, and all workbook files lost links to worksheets with a space in their name.
- One invisible control character, as in text copied from Word, kept a workbook from being saved as XLSX or ODS.
- Grouping rows or columns up to the edge of the sheet ended the application.
- Pasting, filling and formatting wrote into cells under a merged range. Nobody saw it there, and files dropped it.
- Rules took limits that cannot work, such as `=B2`, and counted them as zero. Opened rules with references refused valid entries.
- One hidden row closed its whole group after reopening.
- Opened dates ignored their format, and the formula bar showed the number behind them. `TRUE` and `FALSE` in formulas became errors in ODS files.
- Ctrl with B, C, I, M, N, O, P, S, U, V, W or X did nothing on Windows, where keys arrive by number. Shift+F2 and Shift+Alt with an arrow key never reached their commands while the sheet had the focus. F9 was announced but missing.
- On Linux the equals sign counted as Enter, so `=IF(A1=1,2,3)` ended too early. On Android the letter R on a hardware keyboard counted as Delete.
- In the browser, cutting a range cleared all its cells but kept only one on the clipboard. Cut and paste in a text field went to the cells.

Not changed, because they are outside this roadmap:

- A custom validation formula other than `TRUE` or `FALSE` is kept in the file but not checked. Applying one says so.
- A formula cycle that runs over several worksheets shows an old value instead of an error.
- On a phone-sized screen the menu bar is wider than the window, so Help is out of reach of a finger.
- Android can end an application in the background. Unsaved work is lost then, because only the browser version keeps drafts.

## Platforms

| Environment | Checked | Open |
|---|---|---|
| Windows | On Windows Server 2025, in the real window: a click on the close button, Alt+F4, the message that Windows sends before signing out, dialogs, focus, UI Automation, 100%, 125% and 150%, widths of 768, 740, 690 and 640, a height of 300, maximized, minimized | Two monitors side by side |
| Screen reader | NVDA through search, menus, validation, the question and the file dialog | A person who uses one |
| Temporary files | CSV with one and two worksheets, XLSX and ODS copies, refused XLS, protected originals, canceled dialogs, failing and slow writes | |
| Linux | Builds. Drawn on a virtual display, and ends on a close request | Keyboard and mouse on a real desktop |
| Android | On emulated phones with Android 11 and 16: touch, typing with the on-screen and an attached keyboard, suggestions and corrections, panels above the keyboard, Back in every state, landscape, a small phone, another font size and language | A phone in the hand, and TalkBack, which needs a change in `Broiler.Hosting.Android` |
| WebAssembly | Publishes. In Chromium: example, undo and redo, clipboard with ranges and in text fields, literal formula text, Find, notes, file commands, export notice, recovery with a draft | Firefox, Safari, touch |
| CI | Builds all four hosts, publishes Windows and Linux natively, and runs the tests on Windows and Linux | |

Some first checks ran in Wine, which is not Windows. Everything in the table was repeated on Windows itself.

## Open checks

Use data that may be lost.

1. **A person who uses a screen reader** — Find a word, change a cell, sort, apply a validation, and close with unsaved work. The [speech log](ui-ux-evidence/screen-reader.txt) shows what NVDA says. Only a person can judge whether that is enough to work with.
2. **A phone in the hand** — Enter a few values, change one, open a panel, turn the phone, and press Back in between. Are the buttons large enough, and does anything get in the way?
3. **Two monitors with different scaling** — Move the window to the other one, and open the file dialog there.
4. **A second person** — Go through the table of findings and the changed tests, and note the result in the roadmap.
