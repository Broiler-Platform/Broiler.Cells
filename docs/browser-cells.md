# Cells in the browser

The browser head uses the same sheet model, controls, and file serializers as the
desktop application. File menu/toolbar/keyboard commands are routed through an
optional `CellsView` host callback. A browser build never uses the desktop file
dialog or treats a WASM virtual path as a saved user file.

Open accepts CSV, XLS, XLSX, and ODS files and validates the loaded sheet before
installing it. XLS import supports the codec’s unencrypted Excel 97–2003
(BIFF8) subset. Limits: 100 rows × 100 columns, 2 MiB per file, 16,384 characters per cell
and 250,000 aggregate characters at import/export. Oversized, rejected or partial
CSV input is refused instead of silently clipped. A failed/canceled open retains
the current sheet.

Save and Save As are labeled Export download / Export as in the browser menu.
They serialize the chosen format into a Blob download. Enter an `.xls` filename
to export to Excel 97–2003. If the codec reports a partial XLS export, Cells
reports the limitation and offers no download. Choose XLSX or ODS in that case. `ExportInitiated` does not
prove persistence and does not clear modified state. When the chosen format leaves
content out, the message after the export names the worksheet and the content.
New/Open/Close/Exit ask
whether to export and keep open, explicitly discard, or cancel. Navigation uses
the browser's best-effort unsaved-content warning. The Recovery panel now offers
browser-local IndexedDB checkpoints; export a separate backup because local data
can be evicted or denied. Text that is being typed into a cell is included without
committing it. Text in other fields, such as Find, is not. Restoring creates a separate modified document and retains the source draft.
Undo history, selection and display widths/heights are not checkpointed.

Recovery has distinct page/document identities, bounded debounce, explicit
restore/export/import, confirmed deletion/clear and recoverable schema migration.
Preferences hold only the checkpoint switch. Clearing recovery data leaves the
open sheet intact and pauses automatic checkpoints. Up to 30 drafts are retained;
further drafts are refused with export/delete options, rather than auto-evicting
old content. See the enclosing `docs/broiler-office-web-w5.md` and run
`tests/office-web/verify-w5.ps1` for the recovery acceptance suite.

Workbook formats support typed values and formulas within the codec and Cells
calculation limits. CSV stores active-sheet text. Other spreadsheet programs
may interpret formula-looking CSV text as formulas. Use a workbook format to
retain additional sheets and supported styling. Use Ctrl/Cmd+C, X and V for cells,
ranges and the text in fields; menu/toolbar actions explain these shortcuts when
there is no active native clipboard event.

Undo and redo work as on the desktop, with Ctrl/Cmd+Z, Ctrl/Cmd+Y, the menu and the
toolbar. While a cell or a field is being edited, they belong to its text. The history
lives in the page. It is gone after closing the page, opening another file or restoring
a draft.

Normal publishing uses released NuGet dependencies. The new shared Hosting browser
contracts/adapter are still unpublished, so formal adoption remains a follow-up;
there is no production source-reference fallback. Physical IME/touch, Safari and
accessibility acceptance require device testing.

In the enclosing Office checkout, run `tests/office-web/verify-w4.ps1`. It pins
the SDK/workload, runs the xUnit v3 executable suite, publishes trimmed non-AOT
WASM with locked released dependencies and tests the published artifact in three
browser engines. See the enclosing `docs/broiler-office-web-w4.md` for detailed
scope and the generated `artifacts/web-w4/browser/report.json` for actual results.
