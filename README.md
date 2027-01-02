# Broiler Cells

Broiler Cells is a cross-platform spreadsheet app and reusable .NET grid in the Broiler family. It runs on Windows, Linux, Android, and WebAssembly. A workbook can contain multiple worksheets, each with up to 100 rows and 100 columns (`A1`–`CV100`).

**Status:** Preview. The checkout defaults to `0.1.0-preview.1`, and human review is pending. See the [feature card](FEATURE_CARD.md) for the full inventory and platform boundaries.

## Spreadsheet features

- **Worksheets and editing.** Add, remove, and switch between sheets using the tab bar, and double-click a tab to rename it. Select individual cells, rectangular ranges, or entire rows and columns. Cut, copy, paste, and clear selections. Range copy uses tab-delimited text, and pasting HTML table markup from clipboard text imports the first table’s cell text.
- **Undo and redo.** Every change to the workbook can be undone: typing, pasting, sorting, formatting, rules, notes, links, sizes, and adding or removing worksheets. The menu names the operation. The history holds up to 100 operations.
- **Unsaved work.** The title and the footer show when there are unsaved changes. New, Open, Close, Exit, and the window’s close button offer to save first. Before a save leaves anything out, Cells says what it is.
- **Cell values and formulas.** Use Auto, Text, Number, Boolean, Date, Error, or Formula entry modes. Apply number formats such as currency, percentage, date and time, and scientific notation. Formulas support A1 references, ranges, references to other worksheets such as `Sheet2!A1`, and functions such as `SUM`, `AVERAGE`, and `IF`. See [formula integration](docs/formula-integration.md).
- **Formatting.** Apply bold, italic, underline, alignment, and text wrapping. Open **Format → Cell Appearance** to change text and fill colors or apply inner, outer, or all borders with a choice of color, width, and line style. Use conditional formatting for value comparisons, text matches, duplicates, and color scales.
- **Data tools.** Sort by one or more columns, filter with AutoFilter, and validate entries with picklists and alerts. Use Fill Down, Fill Right, Find & Replace, cell notes, and hyperlinks.
- **Layout and output.** Merge cells, resize rows and columns, and use AutoFit on columns. Toggle gridlines, freeze or split panes, and group or collapse rows and columns. The print setup offers paper size, orientation, and margin options, and the File menu includes PDF export.
- **Browser recovery.** In WebAssembly, open **Office → Recovery** to configure local checkpoints, restore or delete IndexedDB drafts, and import or export recovery bundles. Drafts store visible-sheet text only. **Office → Spreadsheet information** shows details about the open file and browser limits. See the [browser edition guide](docs/browser-cells.md) and [Office menu guide](docs/browser-office-menu.md).

## Spreadsheet files

| Format | What it carries |
| --- | --- |
| XLSX and ODS | Multiple worksheets and supported cell formatting, including text and fill colors and borders. XLSX maps border widths to its presets. |
| XLS | Unencrypted Excel 97–2003 (BIFF8) workbooks with multiple worksheets. Saves require formulas and formatting that the XLS codec can preserve. |
| CSV | Text from the active sheet, including quoted fields and multiline values. |
| TSV, Markdown, HTML | Additional table read/write formats provided by `SheetDocumentSerializer`. |
| PDF | Export of the current worksheet. |

The app’s named open/save options are CSV, XLS, XLSX, and ODS. Use XLSX or ODS if XLS export reports unsupported workbook features. Desktop Save asks for a new filename on the first save of an imported workbook, and before it replaces another file. Workbook imports reject content beyond the 100×100 grid, including ODS content that extends past the limit through repeated rows or columns or cell spans. The workbook codecs preserve the supported spreadsheet model subset. See [spreadsheet file support](docs/spreadsheet-file-support.md) for format-specific limits.

## Editing the grid

- Click a cell to select it and use the arrow keys or **Tab** to move. Double-click or press **F2** to edit in place. The **fx** bar shows the active cell address and lets you edit its contents. Both show the same text while you type. Press **Enter** to commit or **Escape** to cancel.
- Drag across cells to select a rectangle, or hold Shift and press the arrow keys. Click a row number or column letter to select a whole row or column. Shift extends a selection and Ctrl toggles individual headers. **Delete** clears the selected cells. The footer shows the selected range and the number of cells.
- To calculate, choose **Formula** in the list next to the **fx** bar and start with `=`. In Auto mode an expression stays text, and **Calculate as formula** appears after you typed one.
- Drag a header divider to resize a row or column. Double-click a column divider to AutoFit it or a row divider to reset its height.
- Use **Ctrl+O** to open, **Ctrl+S** to save, and **Ctrl+Shift+S** to save as. **Ctrl+Z** undoes and **Ctrl+Y** or **Ctrl+Shift+Z** redoes. **Ctrl+F** finds and **Ctrl+H** replaces. **Ctrl+PageUp** and **Ctrl+PageDown** switch worksheets. The browser uses its native clipboard shortcuts for cut, copy, and paste.
- **F6** moves from the sheet to the worksheet tabs, the menu, the toolbar, the formula bar, and an open panel, and **Shift+F6** goes back. **Escape** closes a panel and returns to the sheet.

## Build, run, and test

Use the .NET 10 SDK specified in [global.json](global.json). Run these commands from the Broiler.Cells repository root. Packages restore from NuGet.org.

```powershell
# Windows
dotnet build Broiler.Windows.Cells.slnx -c Release
dotnet run --project src/Broiler.Cells.Windows -c Release

# Linux with X11
dotnet build Broiler.Linux.Cells.slnx -c Release
dotnet run --project src/Broiler.Cells.Linux -c Release -- --window --until-close

# Android (requires the android workload)
dotnet build Broiler.Android.Cells.slnx -c Release

# WebAssembly (requires the wasm-tools workload)
dotnet publish src/Broiler.Cells.WebAssembly/Broiler.Cells.WebAssembly.csproj -c Release

# Tests (on Windows, some of them open the program for about twenty seconds)
dotnet test --solution Broiler.Cells.Tests.slnx -c Release
```

## Reusable grid

`Broiler.Cells.Core` holds the workbook and sheet models, formula integration, and serializers. `Broiler.Cells.Controls` provides `CellGrid`, `CellControl`, and `CellEditLine` for embedding grids with optional coordinate headers. `Broiler.Cells.UI` provides the shared application view and commands for the four platform projects. See the [application design](docs/design.md) for control APIs and embedding details.

The [UI/UX roadmap](docs/ui-ux-roadmap.md) tracks the 13 review findings, implementation tasks and release checks, and the [UI/UX record](docs/ui-ux-record.md) holds the results, pictures and open checks. The [original roadmap](docs/roadmap.md) records the completed scaffold milestones. The [publication guide](docs/publishing.md) describes the release workflow.

## License

[Apache License 2.0](LICENSE).
