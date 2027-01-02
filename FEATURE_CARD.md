# Feature Card: `Broiler.Cells`

## Identity

| Field | Value |
|---|---|
| **Name** | `Broiler.Cells` (Broiler Cells) |
| **Kind** | Application (with reusable grid control & model libraries) |
| **Status** | First Preview (`0.1.0-preview.1` — spreadsheet preview, pending human review) |
| **Location** | `Broiler.Cells/` (`https://github.com/Broiler-Platform/Broiler.Cells`) |
| **Targets / Platforms** | `net10.0-windows` (Windows Direct2D / Win32), `net10.0` (Linux X11/OpenGL & WebAssembly), `net10.0-android36.0` (Android API 24–36, `android-arm64` / `android-x64`) |
| **Entry Points / Assemblies** | `Broiler.Cells.Core`, `Broiler.Cells.Controls`, `Broiler.Cells.UI`, `Broiler.Cells.Windows`, `Broiler.Cells.Linux`, `Broiler.Cells.Android`, `Broiler.Cells.WebAssembly` |
| **Key References** | [README.md](README.md), [roadmap.md](docs/roadmap.md), [design.md](docs/design.md), [spreadsheet-file-support.md](docs/spreadsheet-file-support.md), [formula-integration.md](docs/formula-integration.md), [browser-cells.md](docs/browser-cells.md), [browser-office-menu.md](docs/browser-office-menu.md), [ui-ux-record.md](docs/ui-ux-record.md) |

---

## Short Brief

Broiler Cells is the cross-platform spreadsheet application and reusable grid component of the Broiler .NET stack. Built on platform-neutral libraries (`Broiler.Cells.Core`, `Broiler.Cells.Controls`, `Broiler.Cells.UI`) and four platform heads (Windows, Linux, Android, and WebAssembly), it supports bounded 100×100 worksheets with typed editing, formulas, range editing, undo and redo, cell formatting, sorting and filtering, and CSV/XLS/XLSX/ODS persistence. It is currently in preview status (`0.1.0-preview.1`) without a completed human review.

---

## Medium Brief

Broiler Cells separates spreadsheet logic (`Broiler.Cells.Core`), reusable grid controls (`Broiler.Cells.Controls`), and shared application chrome (`Broiler.Cells.UI`) from thin Windows, Linux, Android, and WebAssembly heads. Designed both as a standalone spreadsheet app and as an embeddable grid control (including headless/label-free mode), it consumes `Broiler.Documents`, `Broiler.Graphics`, `Broiler.Media`, `Broiler.Input`, `Broiler.UI`, and `Broiler.Hosting.*` packages rather than duplicating low-level rendering or codec code.

Each worksheet operates on a dense 100×100 grid (`A1`–`CV100`) with multi-sheet workbook tabs, typed entry modes (`Auto`, `Text`, `Number`, `Boolean`, `Date`, `Error`, `Formula`), number-format presets, cell appearance (text and fill colors, configurable borders, bold/italic/underline, alignment, and wrap), merged cells, conditional formatting, data validation, auto-filter, sorting, auto-fill, find/replace, cell notes, hyperlinks, freeze/split panes, row/column grouping, printing, and PDF export. XLS, XLSX, and ODS carry multiple sheets and supported cell formatting. XLS covers unencrypted Excel 97–2003 (BIFF8) workbooks. CSV and TSV carry active-sheet text, and the shared serializer can also read and write Markdown and HTML tables. In WebAssembly, the Office menu gives users access to spreadsheet information and local draft recovery for the visible sheet. The app remains in preview pending human review.

### Highlights

- **Primary capabilities:** Multi-sheet 100×100 grid (`A1`–`CV100`); `CSV`/`XLS`/`XLSX`/`ODS` open & save (plus TSV, Markdown and HTML table serialization, printing, and PDF export); typed cells & formulas with references to other worksheets; workbook-wide undo and redo; styling, conditional formatting, validation, sort/filter, freeze/split panes, and auto-fill.
- **Consumers / Audience:** End users on Windows, Linux, Android, and WebAssembly (`broiler-platform.github.io/cell/`); `Broiler.Launcher.Windows` and `Broiler.Launcher.Linux`; `Broiler.Writer` (embeddable `CellGrid` / `CellControl` design target).
- **Key boundaries:** 100×100 max per worksheet (oversized sheets are rejected); no named ranges, macros, charts or pivot passthrough; browser recovery persists visible-sheet text only; no `HUMAN_REVIEW.md` yet.

---

## Full Brief

### 1. Overview & Architecture

Broiler Cells is structured into three shared libraries and four platform heads:

- **`Broiler.Cells.Core` (`src/Broiler.Cells.Core`)**: Owns `WorkbookModel`, `WorkbookHistory`, `SheetModel`, `CellRanges`, `FormatOmissions`, `CellContent`, `CellAppearance`, `CellPosition`, `SheetCalculation`, `AutoFillEngine`, `CellSearchEngine`, `ConditionalFormatEngine`, `DataValidationEngine`, `TableSortEngine`, `WorksheetPrintSetup`, and serializers (`SheetCsvSerializer`, `SheetDocumentSerializer` for XLS/XLSX/ODS, `SheetMarkdownSerializer`).
- **`Broiler.Cells.Controls` (`src/Broiler.Cells.Controls`)**: Platform-neutral reusable UI controls (`CellGrid`, `CellControl`, `CellEditLine`) with coordinate headers (`A–CV`, `1–100`), multi-axis/rectangular selection, interactive column/row resizing, freeze/split panes, and events (`CellCommitted`, `ColumnResized`, `RowResized`, `CellHyperlinkNavigated`, `SelectionChanged`).
- **`Broiler.Cells.UI` (`src/Broiler.Cells.UI`)**: Shared `CellsApp` and `CellsView` composing the menu bar, toolbar, formula/cell-edit line, worksheet tabs, status strip, and panels/dialogs. Most editors share the frame `CellsPanel` (`ConditionalFormatPanel`, `DataValidationPanel`, `FilterDropdownPopup`, `SortDialog`, `NoteEditPanel`, `HyperlinkPanel`, `MessagePanel`, `ValidationAlertCard`). `FindReplacePanel`, `ValidationPicklistPopup`, `CellAppearanceDialog`, and `CellsAbout` stand on their own.
- **Platform Heads**:
  - `Broiler.Cells.Windows`: `WinExe` (`net10.0-windows`), Direct2D rendering, Win32 clipboard, `PublishAot=true` (`win-x64`).
  - `Broiler.Cells.Linux`: `net10.0`, X11/OpenGL rendering and evdev input (`linux-x64`).
  - `Broiler.Cells.Android`: `net10.0-android36.0` (min API 24, `android-arm64` / `android-x64`), Mono build, touch input.
  - `Broiler.Cells.WebAssembly`: `Microsoft.NET.Sdk.WebAssembly` (`net10.0`, `PublishTrimmed=true`), Canvas 2D backend, JS interop, file picker/Blob export, and IndexedDB visible-sheet recovery (`BrowserCellsRecovery`).

### 2. Feature Inventory

| Area / Feature | Status | Details & Notes |
|---|---|---|
| **100×100 Multi-Sheet Workbook** | Implemented | Up to 100×100 cells (`A1`–`CV100`) per worksheet. Sheet tabs support selecting, adding, renaming in place (1–31 characters), and removing sheets. Workbook imports reject content beyond the grid, including ODS content that extends past the limit through repeated rows, repeated columns, or cell spans. |
| **Undo & Redo** | Implemented | `WorkbookHistory` covers every change to cells, formats, rules, filters, notes, links, sizes, panes and worksheets, with the selection and a name for each operation. Up to 100 operations or 200,000 remembered cells. Text that is still being typed has its own undo. |
| **Unsaved Work** | Implemented | Title and footer show unsaved changes. New, Open, Close, Exit and the window's close button offer Save, Discard and Cancel. Content that a format cannot hold is named before anything is written, and a partial file never counts as saved. In the browser, a download does not count as saved either. |
| **Workbook and Table Files** | Implemented | XLSX and ODS open and save all sheets within the supported document model, including text and fill colors and borders on otherwise empty cells. XLSX maps border widths to its presets. XLS export rejects partial results, including unsupported formulas or worksheet settings the codec would omit. Desktop Save protects the original import path on the first save and asks before it replaces another file. CSV and TSV serialize active-sheet text. The core serializer also reads and writes Markdown and HTML tables. |
| **Selection & Clipboard** | Implemented | Select rectangular ranges or whole rows and columns. Cut, copy, paste, and clear selections, with tab-delimited text for copying and pasting rectangular ranges. Pasting HTML table markup from clipboard text imports cell text from the first table. The browser uses its native clipboard events for Ctrl/Cmd+C, X, and V, for ranges and in text fields. |
| **Typed Entry & Number Formats** | Implemented | `Auto`, `Text`, `Number`, `Boolean`, `Date`, `Error`, and `Formula` modes; presets (`General`, integer, decimal, currency, percentage, short/long date, time, datetime, scientific, `@` text) and decimal-place adjustment. Entry modes and presets are lists that show the active choice. |
| **Formulas** | Partial | Uses `Broiler.Documents` `FormulaParser` / `TableFormulaEngine` for A1 references, ranges, arithmetic/comparison/concat, and ~30+ functions (`SUM`, `AVERAGE`, `IF`, `ROUND`, `CONCAT`, etc.) with bounded complexity. References to other worksheets calculate; cycles across worksheets are not reported. Named ranges and volatile functions are unsupported. |
| **Cell Appearance** | Implemented | **Format → Cell Appearance** applies text and fill colors to the selection, with automatic text and no-fill options. Apply outer, inner, or all borders, or clear them. Choose border color, width (1–3), and solid, dotted, or dashed lines. Bold, italic, underline, alignment, and wrap are available separately. |
| **Worksheet Layout & Views** | Implemented | Multiline cells, merge and unmerge, drag-to-resize rows and columns, column AutoFit, gridline visibility, freeze panes, horizontal or vertical splits, and row/column grouping with show and hide detail. |
| **Data Tools** | Implemented | Conditional formatting for value comparisons, text matches, duplicates, and color scales, with a preview. Changing or clearing a rule only affects the range that is shown. Data validation includes picklists and alerts. AutoFilter supports clearing and reapplying filters. Sort A–Z or Z–A or use multiple criteria. Fill Down and Fill Right, Find & Replace, cell notes, and hyperlinks are also available. |
| **Printing & PDF Export** | Implemented | `WorksheetPrintSetup` (paper size, orientation, margins preset, print gridlines/headings), `PrintDialog` host integration, and `file.export-pdf` command (`Broiler.Documents.Pagination` + `Broiler.Documents.Pdf`). |
| **WebAssembly Office Menu & Recovery** | Partial | The Office menu provides Back to Office, Spreadsheet information, and Recovery. Users can configure local checkpoints, restore or delete up to 30 IndexedDB drafts, and import or export a recovery bundle. Drafts store visible-sheet text only. Browser imports enforce a 2 MiB file limit, 16,384 characters per cell, and 250,000 total characters. |
| **Charts, Pivot Tables & Macros** | Out of Scope / Planned | Charts, drawings, macros, pivot tables, external links, and XML parts outside the `Broiler.Documents` model are not preserved; sparse >100×100 grids are a planned follow-up. |

### 3. Surfaces, Formats & Integrations

- **User-facing surfaces:** Standard menu bar (`File`, `Edit`, `Format`, `Data`, `Insert`, `View`, `Window`, `Help`), vector-icon toolbar with labelled overflow, `fx` formula/cell-edit line with active-cell indicator, scrollable grid with row/column headers, worksheet tab bar, footer with selection summary and messages, modeless panels, and modal questions. All of them can be reached with the keyboard.
- **Supported formats:**
  - Named open/save options in the app: `.csv`, `.xls`, `.xlsx`, and `.ods`.
  - Additional read/write formats in `SheetDocumentSerializer`: `.tsv`, Markdown tables (`.md`, `.markdown`), and HTML tables (`.html`, `.htm`).
  - PDF export: **File → Export as PDF** in the shared UI and `.pdf` output through the serializer.
  - Unsupported workbook formats: `.xlsm`, `.xltx`, and encrypted workbooks.
- **Platform integration:** Direct2D/Win32 clipboard on Windows; X11/OpenGL, X11 clipboard, and evdev on Linux; Android touch/hosting; WebAssembly HTML5 shell (`wwwroot/`), Canvas 2D, Blob downloads, and IndexedDB storage.

### 4. Dependencies & Ecosystem

- **Depends on (NuGet packages):** `Broiler.Documents` (`Model`, `Csv`, `Xls`, `Xlsx`, `Ods`, `Pagination`, `Pdf`, `Html`), `Broiler.Graphics` (`Windows`, `Linux`, `Linux.OpenGL`, `WebAssembly`), `Broiler.Hosting.*` (`Windows`, `Linux`, `Android`, `WebAssembly`), `Broiler.Input.*`, `Broiler.Media.Image.Managed`, `Broiler.Native.Windows`, and `Broiler.UI.*` (`Standard`, `TabView`, `ScrollView`, `Edit`, `Menu`, `Toolbar`, `CheckBox`, `ComboBox`, `PrintDialog`, `ColorDialog`, `FileDialog`, `AboutDialog`, `Dialog`, `Window`, `Label`, `Button`, `Tooltip`).
- **Consumed by:** `Broiler.Launcher.Windows`, `Broiler.Launcher.Linux`, and WebAssembly product releases on `broiler-platform.github.io/cell/`; `Broiler.Cells.Controls` is also designed for potential table/grid embedding in `Broiler.Writer`.

### 5. Security, Quality & Review Posture

- **Trust & safety boundary:** Parses untrusted CSV, XLS, XLSX, and ODS inputs; no lossless XML passthrough or security sandbox is claimed, and WebAssembly enforces strict file/cell/character caps before replacing the open sheet. Desktop Save blocks overwriting an imported workbook's original path to guard against codec feature loss.
- **Verification & test suites:**
  - `tests/Broiler.Cells.Tests` (xUnit v3, `net10.0-windows`): covers cell grid/control, selection, resizing, typed cells, formulas, CSV/XLS/XLSX/ODS serialization, worksheets, cell appearance, conditional formatting, data validation, auto-fill, auto-filter, sorting, find/replace, grouping/outline, freeze/split panes, notes, hyperlinks, printing/PDF export, browser command routing, CSV safety, undo and redo, leaving and saving documents, panel scope, layout and painting, focus, what each file format keeps, and complete workflows by mouse and keyboard. `NativeWindowTests` opens the real program and runs on Windows only. `RandomUseTests` uses the application at random and runs on request.
  - CI (`.github/workflows/ci.yml`): builds Windows, Linux, Android, and WebAssembly heads, runs `Broiler.Cells.Tests` on Windows and Linux, and publishes trimmed WebAssembly artifacts. The separate [web artifact workflow](.github/workflows/web-artifact.yml) provisions Chromium, Firefox, and WebKit for browser testing.
- **Human review & licensing:** Apache-2.0 ([LICENSE](LICENSE)). Human review is pending. The checkout defaults to `0.1.0-preview.1`.

### 6. Build, Run & Test

```powershell
# Build and run Windows head
dotnet build Broiler.Windows.Cells.slnx -c Release
dotnet run --project src/Broiler.Cells.Windows/Broiler.Cells.Windows.csproj -c Release

# Build Linux head
dotnet build Broiler.Linux.Cells.slnx -c Release

# Build Android head (requires android workload)
dotnet build Broiler.Android.Cells.slnx -c Release

# Publish trimmed WebAssembly head (requires wasm-tools workload)
dotnet publish src/Broiler.Cells.WebAssembly/Broiler.Cells.WebAssembly.csproj -c Release

# Run test suite
dotnet test --solution Broiler.Cells.Tests.slnx -c Release
```
