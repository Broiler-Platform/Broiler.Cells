# Broiler Cells UI/UX roadmap

**Status** — Implemented in the shared code and verified with automated tests. The checks that need a real Windows desktop, a screen reader or an Android device are open, and so is the review by a second person. A box is ticked when its task was verified, and an open box says what is missing. The [UI/UX record](ui-ux-record.md) holds the evidence. The baseline is the Windows Release build at `12735e5`. The review reproduced 11 findings in Windows and identified two more through source inspection. The numbers below match the review report.

**First delivery goal** — A user can edit a workbook, change worksheets, save or cancel safely, and trust that a rule only changes the intended cells. The next delivery restores the data tools and makes editing reversible. The final delivery completes the formula, search, accessibility and layout work.

Windows is the reference interface. Put workbook behavior in Core, editing behavior in Controls, and shared commands and layout in UI. Keep native close handling and Windows accessibility integration in the host. Check shared changes on Linux, Android and WebAssembly without assuming that Windows symptoms occur there.

## Delivery sequence

| Milestone | Outcome | Depends on | Suggested lead | Engineering days |
|---|---|---|---|---:|
| [M0](#m0) | Reproducible baseline and test fixtures | — | QA and engineering | 1–2 |
| [M1](#m1) | Safe close, save and export | M0 | Desktop and file I/O | 5–8 |
| [M2](#m2) | Correct sheet and rule scope | M0 | Core and shared UI | 4–6 |
| [M3](#m3) | Visible, usable dialogs at launch size | M0 | Shared UI | 5–8 |
| [M4](#m4) | Workbook Undo and Redo | M1, M2 | Core and Controls | 8–13 |
| [M5](#m5) | Reliable first calculation, search and rule selection | M0, M2 for rule editing | Controls and shared UI | 4–6 |
| [M6](#m6) | Accessible focus, readable feedback and more grid space | M3, M5 | UI and Windows host | 4–7 |
| [M7](#m7) | Verified release candidate | M1–M6 | QA and release engineering | 2–4 |

These are planning estimates for one engineer familiar with the codebase, including tests and review. **33–54 engineering days** is the sum of the ranges, before any upstream toolkit work. Re-estimate after M0, especially for native window closing, accessibility and history. No release dates or individual assignments are assumed.

- **First checkpoint** — Complete M1 and M2 before shipping changes that can replace documents or rules. M3 can proceed alongside them. Agree on the document revision and command boundaries before starting history work.
- **Second checkpoint** — Complete M3 and M4. A user can finish a sort or filter, undo an unintended change and return to the saved revision. The sample and search tasks in M5 can start after M0.
- **Release checkpoint** — Complete M5–M7. Integrate changes to `CellsView.cs` in small pull requests grouped by command, panel or layout area. Attach the relevant regression test and before/after evidence to each.

## Finding index

| ID | Priority | Finding | Evidence | Completion check |
|---|---|---|---|---|
| 01 | Critical | Exit loses unsaved edits | Windows | M1.1–1.3 · Cancel and failed saves preserve edits · *tested, native window open* |
| 02 | Critical | Validation edits a hidden sheet | Windows | M2.1–2.2 · stale editors cannot apply · *tested* |
| 03 | Critical | Rules affect cells outside the range | Code | M2.3–2.5 · only targeted cells change · *tested* |
| 04 | Critical | CSV can silently omit work | Code | M1.4–1.5 · export never marks omitted content saved · *tested* |
| 05 | High | Sort and Filter controls are invisible | Windows | M3.1–3.2 · complete both workflows by mouse and keyboard · *tested* |
| 06 | High | Validation footer is off-screen | Windows | M3.3–3.5 · all actions reachable at 1000 × 400 · *tested* |
| 07 | High | Sample quantities total zero | Windows | M5.1 · sample totals 16 and recalculates · *tested* |
| 08 | High | Committed edits lack Undo and Redo | Windows | M4.1–4.5 · undo and redo across sheets · *tested* |
| 09 | High | Windows reports the wrong focused field | Windows automation | M6.1–6.2 · focus follows the visible caret · *tested, screen reader open* |
| 10 | Medium | Formula mode is hard to discover | Windows | M5.2–5.3 · direct mode choice and live draft · *tested* |
| 11 | Medium | Find reports 0 of 1 after navigation | Windows | M5.4 · active result and count agree · *tested* |
| 12 | Medium | Equal To lacks a selected control | Windows | M5.5 · equality can be selected and reselected · *tested* |
| 13 | Medium | Clipped status and crowded workspace | Windows | M6.3–6.5 · full feedback and useful selection summary · *tested* |

<a id="m0"></a>
## M0 — Establish the baseline

- [x] **0.1** Build the reviewed revision. Record OS, DPI, client size, input method and commit with each capture. Save screenshots of startup, Sort, Filter, Validation, Find and the two SUM results using disposable data.
- [x] **0.2** Create reusable fixtures in `tests/Broiler.Cells.Tests`. Include the untouched startup example, a two-sheet workbook with distinct sentinel values, A1:B3 with a list rule, a disjoint rule, and a temporary CSV with a known original byte sequence.
- [x] **0.3** Reproduce the two code findings first. Replace just A2 in the larger rule and inspect all six cells. Open the temporary CSV, add a second sheet, save with it selected, then reopen and compare the file and in-memory workbook. Record any difference from the review.
- [x] **0.4** Identify where the native window can cancel a close before disposal. Prove that a failed or delayed save can be simulated without opening a native picker. Check whether focus and child rendering are controlled by Cells or a Broiler dependency. Record any dependency work separately.
- [x] **0.5** Capture baseline test results and add regression cases alongside each fix. Preserve per-sheet selection, Escape dismissal, the blue selection outline, literal text handling and imported-original protection.

**Exit check** — Every finding has a reproducible case or documented source trace, a named test area and an expected result. The two code risks have recorded outcomes. Keep failed baseline cases out of required CI until their fixes land.

<a id="m1"></a>
## M1 — Protect work during save, export and close

**Start in** `CellsView.cs` (file commands, `TryFileOperation`, `SetDocument`), `CellsWindow.cs`, `CellsApp.cs`, `WorkbookModel.cs` and `SheetDocumentSerializer.cs`.

- [x] **1.1** Track the current workbook revision and last successfully saved revision. Cover all sheets, structure changes, styles, rules, notes and other user changes. Audit the separate validation and conditional format events. Ignore selection, scrolling, initialization and recalculation alone. Show a modified indicator and handle pending in-cell and formula-bar edits before leaving.
- [x] **1.2** Make save completion explicit. Await actual writing, including work posted to the UI dispatcher. Distinguish saved, exported, canceled and failed outcomes. Update the path, title and saved revision only after the corresponding write succeeds. Keep newer edits marked modified if a save completes late.
- [ ] **1.3** Route New, Open, Close, Exit, the window close button and Alt+F4 through one decision. Offer **Save**, **Discard** and **Cancel** for changed workbooks. Prevent duplicate prompts. Keep the current workbook, selection and draft available on cancellation, invalid input, incompatible import or write failure. Replace the document only after a successful read. *Open: the close button and Alt+F4 of the native window. The close guard is in place and compiles, and everything behind it is tested.*
- [x] **1.4** Check for omissions before writing. Cover a single formatted sheet, formulas, extra sheets, rules and a CSV that gained sheets after opening. Prefer XLSX for new workbooks with rich content. For a lossy CSV offer **Save workbook as XLSX**, **Export active sheet as CSV** and **Cancel**. Name the affected sheet and omitted content.
- [x] **1.5** Keep an export separate from the workbook save path and saved revision. A partial export must never satisfy Save during close. Retain staged writes, imported-original protection and XLS partial-export rejection. Disclose known workbook codec limits before a user relies on a save, including unsupported validations and conditional formatting. See [file support](spreadsheet-file-support.md).
- [x] **1.6** Preserve browser file-command delegation and recovery semantics. A browser download or visible-sheet checkpoint cannot prove that a full workbook was saved. Keep host-specific behavior documented.

**Exit check** — Test each exit path with clean, modified, invalid and pending edits. Canceling the picker, simulating a failed write or exporting a subset keeps the workbook open. Saving a supported workbook copy and reopening it restores both sheets. A canceled CSV overwrite leaves the original bytes intact. Verify window close manually.

**Tests** — Extend `MenuAndSerializationTests`, `WorkbookSerializationTests`, `WorksheetTests`, `BrowserCommandRoutingTests` and `BrowserCsvSafetyTests`. Add focused tests for asynchronous close decisions and delayed writes.

<a id="m2"></a>
## M2 — Contain changes to the intended worksheet and range

**Start in** `CellsView.ShowWorksheet`, `SetDocument`, `DataValidationPanel.cs`, `ConditionalFormatPanel.cs`, `SortDialog.cs`, `FilterDropdownPopup.cs` and `SheetModel.cs`.

- [x] **2.1** Bind each open editor to the document, stable worksheet ID and displayed range. Show the sheet name next to the address. Recheck the target before Apply, Clear or Sort, including keyboard submission.
- [x] **2.2** Dismiss sheet-specific panels on a sheet or document change. If a panel contains an edited draft, let the user stay or discard the draft before switching. Invalidate stale callbacks. Include add, switch, remove, rename, New and Open. Check notes and hyperlinks for the same issue.
- [x] **2.3** Reject malformed, empty and out-of-bounds ranges before mutation. Show the error beside the range, move focus there and keep the draft. Remove fallback to the previous selection from Apply and Clear in both rule panels.
- [x] **2.4** Preserve unaffected cells when updating a rule. Subtract the edited rectangle from each intersecting range, retain disjoint ranges and preserve rule settings and order. Share this logic between the panel and `CellsView.ClearSelectedConditionalFormatting`. Keep explicit whole-sheet clearing separate. Apply the operation as a single reversible change.
- [x] **2.5** Exercise value comparisons, duplicate rules and color scales. Preserve the evaluation scope of remaining rule ranges where supported. If an operation cannot preserve it, explain the impact before allowing an explicit broader change.

**Exit check** — Open a Sheet1 rule, add Sheet2 and attempt to submit the old editor. Neither sheet changes. Replacing A2 inside A1:B3 preserves the other five cells. Clearing a center cell in a 3 × 3 rule preserves eight cells. Invalid addresses such as `A?` and `CW101` produce no mutation.

**Tests** — Extend `DataValidationTests`, `ConditionalFormattingTests`, `WorksheetTests`, `TableSortTests` and `AutoFilterTests`. Include pending selection changes, overlapping rules, multiple ranges and an unchanged sheet with the same cell addresses.

<a id="m3"></a>
## M3 — Make dialogs visible and usable

**Start in** `SortDialog.RenderCore`, `FilterDropdownPopup.RenderCore`, `ComputeDesiredBounds`, `CellsView.MeasureCore` and `ArrangeCore`.

- [x] **3.1** Trace the render order for custom surfaces and their children. Compare Sort and Filter with `DataValidationPanel.RenderCore`. Draw controls above the custom background exactly once. Check title, close, header toggle, level buttons, search, OK and Cancel. Verify that clicks land on the visible control.
- [x] **3.2** Give Sort column and order selectors keyboard access. Support Tab, Shift+Tab, Enter and Escape through the whole workflow. Keep filter search, checkboxes and action buttons reachable when the list is long. Cancel must leave data and filters unchanged.
- [x] **3.3** Position panels using available client bounds. Reserve space for the heading and actions, scroll the body when space is tight, and reposition or shrink anchored popups when neither side fits. Recompute on resize and DPI changes. Keep the 1000 × 400 launch size as a regression case.
- [x] **3.4** Render overlays above the grid, worksheet tabs, + button and status area. Block background clicks under panels. Define whether each panel is modal or modeless. Allow Find to navigate cells and keep worksheet changes consistent with M2.
- [x] **3.5** Reuse the layout rules for validation, conditional formatting, notes, hyperlinks and alerts. Add checks for controls outside the viewport, overlap with the footer, stale hit targets and tooltips obscuring focused controls.

**Exit check** — With A1:B3 selected, sort Quantity ascending with headers and verify Pens precedes Paper. Add and remove a second sort key. Search for Pens in the Item filter, apply it and clear it. Complete a list validation and cancel a second one. Repeat with keyboard only and verify the actual rendered controls at launch size.

**Tests** — Extend `TableSortTests`, `AutoFilterTests`, `DataValidationTests` and `ResizeTests`. Assert both layout and rendering. A passing control-tree check alone cannot show whether a button was painted.

<a id="m4"></a>
## M4 — Make committed changes reversible

**Start in** `WorkbookModel.cs`, `SheetModel.cs`, `CellGrid.cs`, `CellEditLine.cs` and the command handlers in `CellsView.cs`.

- [x] **4.1** Introduce history per workbook with a stable worksheet ID, before/after state, selection and an action label. Use M1 revisions to track the saved point. Suppress history during replay. Clear redo on a new edit and reset history when replacing a document.
- [x] **4.2** Treat each committed edit, clear, cut, paste, fill, sort and Replace All as one operation. Capture all affected sheets for workbook-wide replacement. Preserve formulas, typed values, formatting and associated metadata. Canceled, rejected and unchanged edits create no history.
- [x] **4.3** Cover validation, conditional formatting, filters, styles, merge, sizing, notes, links and sheet add, rename and removal. Restore a removed sheet with its identity, order, content and selection. Keep the removal confirmation and change its “no undo” warning only when restoration works.
- [x] **4.4** Expose Undo and Redo in Edit and the toolbar with action names, availability and shortcuts. Route Ctrl+Z and Ctrl+Y to the workbook when the grid has focus. Preserve text-editor undo during live edits and browser clipboard and editing behavior.
- [x] **4.5** Bound memory use for repeated 100 × 100 edits. Measure representative paste, sort and undo sequences before choosing a history limit. Keep the modified indicator correct if the saved revision drops out of retained history.

**Exit check** — Edit, save, paste a range, sort and switch sheets. Undo twice to restore the saved contents, selection and clean indicator. Redo both operations, undo once, then edit and confirm redo is unavailable. Undo a sheet removal and a multi-sheet Replace All. Reopening another workbook cannot replay earlier edits.

**Tests** — Add `WorkbookHistoryTests`. Extend `CellGridTests`, `MergedCellsAndClipboardTests`, `AutoFillTests`, `WorksheetTests` and `FindAndReplaceTests`. Compare complete affected state before and after each round trip.

<a id="m5"></a>
## M5 — Fix first-use calculations, Find and rule selection

- [x] **5.1** Replace duplicated startup data in `CellsWindow.cs` and `CellsApp.CreateDefaultSheet` with a shared sample factory. Initialize B2 and B3 with numeric `SetInput` calls before establishing the clean revision. Label the example clearly and keep File → New blank. Preserve literal strings in other initialization and import paths.
- [x] **5.2** Replace the cycling Type and Preset buttons in `CellsView` with keyboard-accessible lists that show the active choice. Offer **Calculate as formula** for manually typed expressions beginning with `=`. Preserve Auto and Text literal behavior, apostrophe escaping and safe clipboard and file input.
- [x] **5.3** Keep the in-cell draft and formula bar synchronized through `CellGrid` and `CellEditLine`. Avoid duplicate commits and recursive input events. Escape restores both views. Enter commits once, shows the result in the grid and retains the expression in the formula bar.
- [x] **5.4** Use consistent worksheet IDs in `CellsView` search refresh, Find Next and Find Previous. Pass the same sheet identity to `CellSearchEngine.FindAll` and navigation. Display the total before navigation, the selected index after navigation and a clear no-match state. Refresh after replacement.
- [x] **5.5** Share rule choices between the Format menu and `ConditionalFormatPanel`. Add Equal To, show the current operator visibly and through accessibility APIs, and display a short preview of the range, condition and style. Check the additional control at compact widths.

| Workflow | Acceptance check | Regression suites |
|---|---|---|
| Startup calculation | In Formula mode both `=SUM(B2:B3)` and `=SUM(12,4)` return 16. Changing B3 to 5 as a number updates the range total to 17. | `FormulaIntegrationTests`, `TypedCellTests` |
| Entry | Formula can be chosen directly. Type an expression, switch editor focus and cancel. Both views agree and no edit is recorded. Pasted formula-like text stays literal in Text mode. | `ToolbarAndEditLineTests`, `NumberFormatPresetsTests`, `BrowserCsvSafetyTests` |
| Find | Ctrl+F → Pens → Enter selects A3 and reads 1 of 1. Next and Previous wrap correctly with identical cell addresses across sheets. | `FindAndReplaceTests` |
| Equality | Open Equal To, choose another operator, reselect equality and apply to B2:B3 with value 12. Only B2 matches. | `ConditionalFormattingTests` |

**Exit check** — All four workflows pass on a clean sample with mouse and keyboard. Record the expression, displayed result and selected operator in the review evidence.

<a id="m6"></a>
## M6 — Align accessibility, feedback and workspace layout

**Start in** `CellsWindow.cs` and its `WindowsAutomationBridge`, shared panel focus handling, `CellsView.cs`, `CellControl.cs` and `CellEditLine.cs`.

- [x] **6.1** Trace keyboard focus from opening a panel through the UI session to Windows UI Automation. Expose the actual focused editor, its name and value. Exclude hidden panel controls from active navigation. Replace ambiguous symbol-only accessible names with action names.
- [ ] **6.2** Define a visible focus order and return focus to the invoking control or active cell after dismissal. Keep modal focus inside the dialog. Announce changed selection, search counts and validation errors. Test using a screen reader as well as automation snapshots. *Open: the pass with a screen reader. Order, return of the focus, dialogs and announcements are tested.*
- [x] **6.3** Remove the fixed 300-pixel status cap. Give feedback the available width and provide a keyboard-accessible way to read long text. Keep file failures and destructive confirmations visible until resolved. Never rely on a clipped status line to explain potential data loss.
- [x] **6.4** Keep the current cell address by the formula bar. Use the footer for range and cell count, such as **A1:B3 · 6 cells**. Group toolbar commands by purpose, label overflow actions and show shortcut hints. Verify the active state of formatting toggles.
- [x] **6.5** Prototype inline tab rename and an accessible worksheet menu for rename and removal. Keep add and sheet navigation discoverable. Reduce secondary controls at small heights. Compare visible rows, action reachability and task steps against M0 before choosing the layout.

**Exit check** — With B2 selected, Ctrl+F and typing Pens exposes Find text with value Pens. Validation exposes Source when it has the caret. Escape restores focus. At launch size and maximized, long file failures can be read in full, the selection summary is correct and at least the baseline number of rows remains usable. Verify narrow widths and long sheet names.

**Tests** — Extend `SelectionTests`, `ToolbarAndEditLineTests`, `ResizeTests` and `WorksheetTests`. Add a Windows-only focus check or a repeatable manual script where the test runner lacks a desktop.

<a id="m7"></a>
## M7 — Verify the release candidate

- [ ] **7.1** Run the Release build and full test suite below. Compare to the M0 baseline and record the commit, test totals and any failures. Use the existing [CI workflow](../.github/workflows/ci.yml) for Linux, Android and WebAssembly builds and Windows and Linux test runs. *Open: the CI run. The Release build and the full suite pass on Linux, and the Linux and WebAssembly builds succeed.*
- [ ] **7.2** Repeat the matrix below with disposable data. Attach before/after screenshots for visual findings, focus traces for accessibility, and reopened workbook or byte comparisons for persistence. Record platform-specific exceptions with an owner. *Open: the rows for Windows and Android. Files, Linux and Chromium are checked.*
- [x] **7.3** Update [README](../README.md), [feature inventory](../FEATURE_CARD.md), [formula behavior](formula-integration.md), [file limitations](spreadsheet-file-support.md) and [browser guidance](browser-cells.md). Update browser shell text about undo only for behavior verified there.
- [ ] **7.4** Review all 13 rows against the candidate. Record the fixing commit, evidence and reviewer for each. Treat unresolved critical or high findings as release blockers. Keep any deferred medium finding open with an explicit decision. Mark the roadmap complete only when all 13 pass. *Open: the review by a second person.*

| Environment | Required checks |
|---|---|
| Windows 1000 × 400, maximized and resized across 700 and 760 pixels wide | Check toolbars, sheet tabs, overlays, focus, selection, long messages and all M3 workflows. |
| Windows at 100%, 125% and 150% scaling | Check text, focus indicators, pointer targets, scroll access and footer visibility. Include keyboard-only and screen-reader passes. |
| Temporary local files | Test CSV with one and two sheets, XLSX and ODS copies, rejected XLS export, protected originals, canceled pickers and simulated write failures. |
| Linux desktop | Smoke-test shared panel layout, file commands, native close behavior and keyboard history. |
| Android | Check touch activation, narrow layouts, virtual keyboard overlap and access to dialog actions. |
| WebAssembly | Check browser command routing, literal CSV input, clipboard, export warnings, editor undo and recovery limitations. |

```powershell
dotnet build Broiler.Windows.Cells.slnx -c Release
dotnet test --solution Broiler.Cells.Tests.slnx -c Release
dotnet run --project src/Broiler.Cells.Windows -c Release --no-build
```

**Exit check** — A reviewer can reproduce the baseline, verify the fix and locate a regression test or manual record for every finding. Record any untested platform explicitly. A successful build alone does not establish visual or accessibility behavior.
