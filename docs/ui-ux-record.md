# UI/UX record

This record belongs to the [UI/UX roadmap](ui-ux-roadmap.md). It says what was changed for each of the 13 findings, how it was checked, and what still has to be checked on a real desktop or device.

**State** — All 13 findings are fixed in the shared code and covered by automated tests. Four things could not be checked where this work was done: the native Windows window, display scaling on a monitor, a screen reader, and an Android device. The [open checks](#open-checks) list them as a script. Until they pass and a second person has reviewed the table below, the roadmap stays open.

## How it was checked

| | |
|---|---|
| Baseline | `12735e5`, built in Release: no warnings, 393 tests, all passed |
| Candidate | The branch that contains this file: no warnings, 1050 tests, all passed |
| System | Ubuntu 24.04 container, .NET SDK 10.0.116, no Windows desktop |
| Interface | The complete shared application, laid out and painted by the toolkit's software renderer at 1000 × 400 and eight other sizes, down to 667 × 267, which is the launch size at 150% scaling |
| Input | Keys and clicks through the adapter that the Windows host uses. A key arrives by number, is followed by its character, and is released |
| Focus | Read from `WindowsAutomationBridge`, the class that answers Windows UI Automation, inside the test process |
| Random use | `RandomUseTests` presses, types and clicks 15,000 times at random. Nothing may crash, the focus stays visible, undo and redo lead back exactly, and files lose nothing without a note. It runs on request |
| Browser | The published WebAssembly build in Chromium |
| Linux | The program on a virtual X11 display with Mesa |

The pictures show the same steps before and after, at 1000 × 400 and 100% scaling, with the font of the container. Segoe UI on Windows is a little narrower.

`CellsStage` in the test project is the tool behind all of this. It starts the whole application without a native window, so each check below can be repeated with `dotnet test --solution Broiler.Cells.Tests.slnx -c Release`.

To make sure that the tests notice the original problems, each of the 13 findings was put back on purpose, one at a time. The tests failed every time.

## Findings

| ID | What changed | Tests | Pictures |
|---|---|---|---|
| 01 Exit loses edits | New, Open, Close, Exit and the close request of the window share `LeaveDocument`. It finishes typing, settles open panels, and offers Save, Discard and Cancel. A guard answers `WM_CLOSE` before the window destroys itself | `DocumentCloseTests` | [after](ui-ux-evidence/after/exit-question.png) |
| 02 Validation edits a hidden sheet | Every editor is bound to its worksheet and checks it again before a change. It closes when the worksheet goes away, and asks first if it has entries | `PanelScopeTests` | |
| 03 Rules reach outside the range | `CellRanges.Subtract` cuts the edited rectangle out of each rule. Order, settings and separate ranges stay. Duplicates and color scales explain the effect first | `CellRangesTests`, `DataValidationTests`, `ConditionalFormattingTests`, `PanelScopeTests` | |
| 04 CSV omits work | `FormatOmissions` compares the workbook with the format before writing. A partial file is an export and never counts as saved | `SaveSafetyTests`, `FormatOmissionsTests`, `FileRoundTripTests` | [before](ui-ux-evidence/before/csv-save.png), [after](ui-ux-evidence/after/csv-save.png) |
| 05 Sort and Filter are invisible | One frame draws the surface first and the controls last. Before, the surface was painted over them | `PanelPaintingTests`, `DataToolWorkflowTests` | [before](ui-ux-evidence/before/sort.png), [after](ui-ux-evidence/after/sort.png), [filter before](ui-ux-evidence/before/filter.png), [filter after](ui-ux-evidence/after/filter.png) |
| 06 Validation footer off-screen | The body of a panel scrolls and its actions stay. Panels stay between the menu and the lower edge at every size | `PanelLayoutTests` | [before](ui-ux-evidence/before/validation.png), [after](ui-ux-evidence/after/validation.png) |
| 07 Quantities total zero | One example for all hosts, `CellsSample`, with numbers in B2 and B3 | `EntryAndSearchTests` | [before](ui-ux-evidence/before/sum.png), [after](ui-ux-evidence/after/sum.png) |
| 08 No Undo and Redo | `WorkbookHistory` with menu, toolbar and keys | `WorkbookHistoryTests`, `UndoCommandTests` | |
| 09 Wrong focused field | A menu gives the focus back after its command ran. The view now keeps it in the panel that was opened, and never leaves it on something hidden | `WorkspaceTests`, `DataToolWorkflowTests` | |
| 10 Formula mode is hidden | Lists for the entry mode and the format, *Calculate as formula* for a typed expression, and one draft for the cell and the formula bar | `EntryAndSearchTests`, `ToolbarAndEditLineTests` | |
| 11 Find reports 0 of 1 | Listing, counting and moving use the same worksheet identity | `EntryAndSearchTests`, `FindAndReplaceTests` | [before](ui-ux-evidence/before/find-navigated.png), [after](ui-ux-evidence/after/find-navigated.png) |
| 12 Equal To is missing | The menu and the panel read one table, `RuleChoices`. The rule is always shown and named | `EntryAndSearchTests` | [before](ui-ux-evidence/before/equal-to.png), [after](ui-ux-evidence/after/equal-to.png) |
| 13 Clipped status, little room | The footer shows the selection and gives the message the rest. *More* opens it in full. Failures stay until they are closed | `WorkspaceTests` | [before](ui-ux-evidence/before/startup.png), [after](ui-ux-evidence/after/startup.png), [message](ui-ux-evidence/after/message.png), [toolbar](ui-ux-evidence/after/overflow.png) |

Two existing tests expected the faulty behavior and were changed: `SheetModel_DataValidations_Management_And_Events` removed a whole rule for one cell, and `CellStylingAndDimensionsSurviveEditing` expected a formatted number without its format. `MenuBarHasExpectedStructureAndItems` now starts the Edit menu with Undo and Redo. `NewDocumentDropsOldWorkbookAndPagingKeepsSelectedTabVisible` marks its worksheets as saved before it drops them.

## Decisions

- **Leaving** — Typing is finished before the question. A value that is refused keeps the editor open and nothing is asked. After Cancel the text is in its cell and can be undone. Every open window is settled, and a workbook that is open in two windows is asked about once.
- **Outcomes of a save** — Saved, exported, canceled or failed. Only *saved* changes the path, the title and the saved revision. The revision is noted when writing starts, so an edit made meanwhile stays unsaved. A second write waits for the first.
- **Panels are modeless** — The sheet stays usable next to them. One editor is open at a time, and Find stays open beside it because it is used for moving around. Questions, the file dialog, printing and the appearance dialog are modal.
- **Undo while typing** — The text box has its own undo. Ctrl+Z reaches the workbook when nothing is being typed and no other text field has the focus.
- **Focus** — F6 and Shift+F6 move between menu, toolbar, formula bar, formats, sheet, tabs, footer and an open panel. Tab moves through cells in the sheet and through controls elsewhere. The toolbar is one stop, and the arrow keys move along it. Escape returns to the sheet.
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

These come from Broiler packages. Cells works around them or lives with them. Each would be a change in its own repository.

| Package | Limit | In Cells |
|---|---|---|
| `Broiler.Graphics.Windows` | `Direct2DWindow` destroys its window on `WM_CLOSE` and cannot be asked to wait | `CellsWindowCloseGuard`, as in Broiler Writer |
| `Broiler.Graphics.Linux.OpenGL` | `IsCloseRequested` stays true for good | The question is asked once. After Cancel the footer names File > Exit |
| `Broiler.UI.Menu.Standard` | Gives the focus back after the command ran, does not paint shortcuts, does not show that it has the focus, and ignores Alt with a letter | The view keeps the focus and marks the menu. Toolbar tips and labels show the shortcuts |
| `Broiler.UI.Toolbar.Standard` | Hidden buttons show an icon only | The view draws the label and the shortcut |
| `Broiler.UI.ComboBox.Standard` | The list does not scroll and reports no value to UI Automation | Lines get lower in small windows, the choice is part of the name, and Sort lists at most 24 columns |
| `Broiler.UI.Edit.Standard` | Reports Enter without Shift | Find notes whether Shift is down |
| `Broiler.UI.FileDialog.Standard` | Replaces files without asking, and drops the folder of a typed path | Cells asks before replacing. The folder has to be chosen in the dialog |
| `Broiler.Documents.Ods` | Refuses many number formats, and reads *at least* and *at most* in a validation as *equal to* | `FormatOmissions` names both before saving |
| `Broiler.Hosting.Linux`, `Broiler.Hosting.Android` | Keys keep the number of their system | `CellsApp` gives them the number that the controls expect |
| `Broiler.UI.Standard` | Tab is left to the application | `CellsKeys` and `MoveFocusInDialog` |

## More defects found on the way

Fixed:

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
- On a phone-sized screen the menu bar is wider than the window, so Window and Help are out of reach of a finger.
- Windows can end the program when the user signs out, without a question about unsaved work.

## Platforms

| Environment | Checked | Open |
|---|---|---|
| Windows | Builds. Layout, focus and input through the shared code and the Windows adapters | The native window, scaling, a screen reader, native dialogs |
| Temporary files | CSV with one and two worksheets, XLSX and ODS copies, refused XLS, protected originals, canceled dialogs, failing and slow writes | |
| Linux | Builds. Drawn on a virtual display, and ends on a close request | Keyboard and mouse on a real desktop |
| Android | The activity compiles against the Android 36 reference libraries | Build of the package, touch, the on-screen keyboard |
| WebAssembly | Publishes. In Chromium: example, undo and redo, clipboard with ranges and in text fields, literal formula text, Find, notes, file commands, export notice, recovery with a draft | Firefox, Safari, touch |
| CI | | The workflow runs for pull requests and on `main` |

## Open checks

For one person with Windows and a screen reader. Use data that may be lost.

1. Start `Broiler.Cells.Windows`. Type in D4 and press the close button of the window. The question appears. **Cancel** keeps the text. Repeat with Alt+F4, with Alt+F4 twice, and with the window minimized and closed from the taskbar.
2. Choose **Save** in that question, cancel the file dialog, and check that the window stays. Save to a write-protected folder and read the whole message.
3. Open Data > Data Validation at 100%, 125% and 150% scaling, and move the window between two monitors with different scaling. Every button of the panel stays in reach.
4. Turn on Narrator or NVDA. Press Ctrl+F and type Pens: *Find text* and *Pens* are read. Press Enter: *1 of 1* is read. Press Escape and the arrow keys: each cell is read. Apply a validation without items: the error is read.
5. Use the keyboard only: F6 to the menu, Data > Sort, choose Quantity, sort, Ctrl+Z.
6. On Android, open a panel with the on-screen keyboard visible and reach its buttons. Press Back with an open panel, with unsaved work, and in the question.
7. Run the CI workflow, and have a second person go through the table of findings.
