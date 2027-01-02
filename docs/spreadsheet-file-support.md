# Spreadsheet file support in Broiler Cells

Cells uses the `Broiler.Documents.Ods`, `Broiler.Documents.Xls`, and
`Broiler.Documents.Xlsx` NuGet codecs for workbook files. Keep original
workbooks as backups when converting between formats.

## Available now

- Desktop Open and Save As offer CSV, XLS, XLSX, and ODS. The extension selects
  the codec. The WebAssembly picker accepts the same formats and the export dialog
  downloads them with the corresponding MIME type.
- XLS supports unencrypted Excel 97–2003 (BIFF8) workbooks within the codec’s
  supported subset. If the codec reports a partial XLS export, Cells stops the
  save and suggests XLSX or ODS.
- Worksheet tabs select a separate editing grid for each worksheet. Pending edits
  are committed before switching; each sheet retains its selected cell. Previous/next
  controls page through tabs when the window is narrow or the workbook has many sheets.
- Use **+** to add a sheet. Double-click its tab, press F2 on it or choose **Rename** to
  change its name in place. **Remove** followed by **Confirm remove** deletes it, and
  switching sheets cancels that. In narrow windows both are in the **⋯** menu. Undo
  brings a removed worksheet back with its content, place and selection. The last
  worksheet cannot be removed. Names must be unique ignoring case, contain 1–31
  characters and avoid Excel's forbidden characters.
- XLS, XLSX, and ODS export writes every worksheet's edits, names and structural changes, within
  Documents' supported subset. CSV exports only the currently selected worksheet.
  Newly opened workbooks select their first sheet; active-sheet persistence and
  drag reordering are not implemented.
- Unchanged cells retain their typed value, cached display text, formula, number
  format, shading and spans to the extent the Documents reader/writer supports them.
  The Cells grid displays supported row heights, column widths and cell styles.
  Typed editing and number-format controls are available; see the completed P1
  section below.
- Empty rows and columns preserve cell coordinates. Explicit blank cells work around
  the ODS writer's current positional treatment of sparse cell sequences.
- Each worksheet must fit within 100 rows and 100 columns. A larger worksheet,
  including a non-visible worksheet, causes import to fail without replacing the
  open grid. No automatic truncation is performed.
- Reader diagnostics appear in the desktop import status or browser operation status.
  Failed/rejected reads do not replace the open sheet; partial results are identified
  as basic imports. Desktop writes stage output before replacing the destination.
- Desktop Save on an imported workbook opens Save As. Choosing the original import
  path is refused; choose a different filename. Subsequent saves to that copy work.
  This protects originals from basic-codec or unsupported-feature losses.
- Save As asks before it replaces a different file that already exists.

## Saving, exporting and leaving

A save has one of four outcomes:

| Outcome | What happened | Path, title and unsaved mark |
|---|---|---|
| Saved | The file holds everything in the workbook | Updated after the file was written |
| Exported | The file holds a part, such as one worksheet or a PDF | Unchanged |
| Canceled | Nothing was written | Unchanged |
| Failed | Nothing usable was written, and an existing file is as before | Unchanged. The reason stays on screen until it is closed |

Before writing, Cells compares the workbook with what the format can hold and names
the worksheets and content that would be left out:

- **CSV and TSV** hold the text of the active worksheet. With more worksheets, formulas,
  number formats, styles, notes, links, merged cells or rules, Cells offers to save the
  workbook as XLSX, to export the worksheet, or to cancel. A new workbook with such
  content is proposed as XLSX from the start.
- **ODS** refuses number formats with several parts, times or exponents, such as the
  Currency, Time and Scientific presets. Cells then offers XLSX instead. It also asks
  before saving custom validations and those with "greater than or equal to" or "less
  than or equal to", because their conditions would change. The message after saving
  mentions smaller losses: font, alignment and number format of empty cells, transparent colors,
  sizes, hidden rows and row groups after the last entry, and whether a filter shows
  blank cells.
- **XLS** is only written when it can hold the whole workbook. It has no notes, links,
  merged cells, panes, filters, validations or conditional formats, and only simple
  formulas and the colors of its palette.
- **XLSX** holds everything that Cells can create. Border widths become the nearest
  preset.
- **HTML, Markdown and PDF** are always exports.

Links lead to a web address, a mail address or a place in the workbook such as
`'My sheet'!B2`. Files keep no other links, so Cells does not accept any. Invisible
control characters in a text are left out of XLSX and ODS files, and line breaks copied
from Word become normal ones.

`FileRoundTripTests` saves and reopens everything that the interface can create in every
format. It fails when something gets lost without being named here.

New, Open, Close, Exit and the window's close button ask about unsaved changes. Text
that is still being typed is entered first. An export, a canceled dialog or a failed
write keeps the workbook open. Opening replaces the workbook only after the other file
was read completely.

## Important limitations

Supported formulas are **calculated and recalculated** using the Documents evaluator,
including references to other worksheets. Imported cached answers are replaced, and
unsupported formulas show explicit errors. The complete Excel/ODF function sets are not
supported. Formula strings remain available for editing/export.
Renaming/removing a worksheet does not rewrite references. Auto/Text entry keeps
formula-like text literal; explicit Formula mode evaluates the supported subset.
Cross-format conversion is limited to Documents' common model.

There is no package-level lossless passthrough: charts, drawings, embedded objects,
macros, pivot tables, external links, print settings and other XML parts outside the
model can be dropped. Conditional formatting and validations are kept as far as Cells
can show them. Retaining an untouched
worksheet means retaining its **supported model data**, not every original package part.
CSV intentionally exports only the visible worksheet's formatted strings and does not retain
workbook metadata. Numbers entered in Auto/Number mode are exported as numeric values; Text mode preserves literal strings.

Browser limits remain 2 MiB per imported/exported file, 16,384 characters per visible
cell and 250,000 total visible characters at import/export. Browser-local recovery
stores **only visible worksheet strings**. Recovery restores a `.csv` document and
warns that other worksheets, typed values, formulas and formatting were not recovered.
Export a workbook copy separately; recovery is not a workbook backup.

## Completed P1: worksheet tabs and selection

A workbook owns independent `SheetModel` grids and import metadata per worksheet.
Selection does not mark the workbook modified; editing any sheet, adding, renaming
or removing does. Desktop and WebAssembly share these operations. Workbook exports
serialize all grids rather than projecting every edit into the first worksheet.

## Completed P1: typed editing and number formatting

The list next to the formula bar offers Auto, Formula, Text, Number, Date, Boolean and
Error and shows the active mode. Enter content in the edit line and choose **Apply
value** to explicitly convert the selected cell. Ordinary in-cell/edit-line commits also use the selected
entry mode. Changing mode alone does not reinterpret an untouched cell. Invalid
explicit values leave the old cell intact and report an error; correct or cancel
the entry before switching sheets/exporting.

- Auto recognizes invariant numbers, TRUE/FALSE, ISO `yyyy-MM-dd` dates and
  `yyyy-MM-ddTHH:mm:ss` date-times, and supported spreadsheet error tokens.
  Leading-zero identifiers such as `00123` remain text. A leading apostrophe forces
  text and is omitted from display/export. Formula-like input is literal in Auto.
- Text forces literal text. Number uses a finite invariant floating-point value.
  Boolean accepts TRUE/FALSE; Date uses the ISO forms above and a numeric spreadsheet
  date serial. Error accepts the supported Documents error tokens.
- Formula requires `=` and an expression. It stores the expression and calculates the supported subset; unsupported expressions show errors.
- The grid renders formatted text; editors show raw values or formula source.
  Number-format changes preserve raw values. Choose a preset in the list, which shows
  the format of the active cell, or enter a code and use **Apply format**:
  examples include `General`, `0`, `0.00`, `#,##0.00`, `0.0%`, `$#,##0.00`,
  `yyyy-mm-dd`, `yyyy-mm-dd hh:mm:ss`, and `@`.
- XLSX export writes number-format style records. The ODS adapter writes basic
  numeric, percentage, dollar-currency, text and ISO date/time styles and restores
  those styles on import. Other custom ODS formats are refused before replacing
  a destination; use XLSX for those. General formatting follows Documents' formatter,
  and UI formatting uses invariant culture. Arbitrary locales, conditional formats,
  advanced custom ODF styles, 1904-calendar normalization and the fictitious Excel
  leap day are not complete interoperability claims.
- Typed dates, booleans and errors round-trip alongside numbers/text/formulas on
  all worksheets. A compatibility adapter handles the published preview.29 codecs'
  omissions in format writing and ODS date/error interpretation.
- CSV and browser-local recovery remain text projections; they do not retain typed
  values, formats, formulas or additional worksheets. Use XLSX/ODS for typed backups.

## Remaining roadmap

| Priority | Work | Completion criteria |
|---|---|---|
| Done | Worksheet tabs and selection | Switch/edit/add/remove/rename sheets with independent grids; see above. |
| Done | Typed editing and number formatting | Basic typed entry and formatting; interoperability limits are documented above. |
| Done (basic) | Formula integration | Documents evaluator, dependency ordering, cache refresh and error reporting. |
| P1 | Workbook-aware browser recovery | Versioned typed workbook snapshots with tests for formulas, additional sheets and restore compatibility. |
| Done (export) | Import/export diagnostics UI | Losses are named and decided before an export; see above. A dialog for all import diagnostics is open. |
| P1 follow-up | Workbook formulas | Rewrite references on rename, report cycles across worksheets and broaden spreadsheet conformance. |
| Implemented | Cell appearance | Configurable text color, fill and cell borders. XLSX and ODS round trips are covered by automated tests. See [implementation plan](#cell-appearance-implementation-plan). |
| P2 | Larger/sparse sheets | Replace the dense 100×100 model and bound resource use while retaining worksheet positions. |
| P2 | Fidelity extensions | Expand Documents support or preserve unsupported package parts where safe; add Excel/LibreOffice interoperability fixtures. |
| P2 | Rich spreadsheet operations | Structural row/column editing and named ranges. Selections, range clipboard, undo/redo, filtering and sorting are done. |

## Cell appearance implementation plan

Open **Format → Cell Appearance** or **Appearance** in the toolbar. Choose text
color, fill or a border preset to open the shared color chooser, then confirm
the color to apply it. The reset buttons restore automatic text color, no fill
or no borders. In **Cell borders**, select a **Width** from 1 to 3 and a
**Line style** (Solid, Dotted or Dashed). The line preview updates before you
choose a border preset. ODS preserves the
selected width. XLSX maps it to the widths available for that line style.

**Implemented scope.** Apply text color, fill and borders to the current selection,
including empty cells. Offer automatic text color, no fill, and no borders.
Choose outer, inner or all-border presets for rectangular ranges and set the
line color, width and style. Keep the existing bold, italic, underline,
alignment, wrap and number-format actions available alongside the new controls.
Additional border patterns and font family or size controls can follow.

1. **Model and commands.** Reuse `CellContent.Font.Foreground`, `Shading`,
   `Borders` and the corresponding `SheetModel` setters. Give each command an
   explicit reset and update only the targeted properties. Preserve values,
   formulas, number formats and unrelated styles. Define shared-edge ownership
   so applying or clearing borders produces consistent results across adjacent
   cells. Treat a merged range as one visual cell and operate on its perimeter.
2. **Controls and rendering.** Extend the shared `CellsView` format commands and
   toolbar with color controls and border presets. Reuse the selection iterator,
   apply presets per selected rectangle and leave gaps between disjoint
   selections untouched. Show mixed styles in the controls. Route the same
   commands from the browser menu where applicable. Reuse `CellGrid` rendering
   and preserve conditional-format precedence, number-format colors, the theme
   defaults and selection visibility.
3. **Persistence.** Audit the XLSX and ODS adapters in Broiler.Documents for
   text color, fill and per-edge border support in both directions. Preserve
   style-only empty cells. In `SheetDocumentSerializer`, distinguish explicit
   resets from unchanged imported styles: the current default-value fallbacks
   can restore old fill or borders on export. Extend codec mappings where needed
   and report styles the chosen output format cannot retain. CSV continues to
   export cell text. Include styles in the separately planned workbook-aware
   browser recovery.
4. **Verification.** Cover single-cell, rectangular and disjoint selections,
   formatted empty cells, merged ranges, shared edges and explicit resets.
   Verify that formatting preserves values and formulas, and that edits preserve
   styles. Test import, save and reopen in XLSX and ODS, including removal of
   imported styles. Verify command routing and inspect the formatting in Windows
   and WebAssembly with scrolling, selection and conditional formatting active.

The XLSX and ODS codecs preserve these styles, including formatted empty cells.
CSV and TSV exports indicate that formatting is omitted. The browser's current
recovery still stores the visible worksheet as text; retaining workbook styles is
part of the separate workbook-aware recovery milestone.

## Validation

Automated tests cover both codecs: typed/formula/extra-sheet retention, multi-sheet edits and structural round trips, tab selection, edit commits, confirmed removal, naming validation, sparse
coordinates, literal formula-like text, Unicode and multiline text, oversized-sheet
rejection, protection of desktop originals, and failed exports leaving files intact.
Windows and WebAssembly builds are checked. Visual spreadsheet fidelity in other programs
still needs manual verification. The [UI/UX record](ui-ux-record.md) lists the checks of
saving and leaving.

See [Formula integration](formula-integration.md) for the evaluator assessment, supported functions, calculation limits and remaining work.
