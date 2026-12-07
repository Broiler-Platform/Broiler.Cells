# Feature Card: `Broiler.Cells`

## Identity

| Field | Value |
|---|---|
| **Name** | `Broiler.Cells` (Broiler Cells) |
| **Kind** | Application (with reusable grid control & model libraries) |
| **Status** | First Preview (`0.1.0-preview.1` — Version 3 scaffold + extended spreadsheet features implemented; pending human review) |
| **Location** | `Broiler.Cells/` (`https://github.com/Broiler-Platform/Broiler.Cells`) |
| **Targets / Platforms** | `net10.0-windows` (Windows Direct2D / Win32), `net10.0` (Linux X11/OpenGL & WebAssembly), `net10.0-android36.0` (Android API 24–36, `android-arm64` / `android-x64`) |
| **Entry Points / Assemblies** | `Broiler.Cells.Core`, `Broiler.Cells.Controls`, `Broiler.Cells.UI`, `Broiler.Cells.Windows`, `Broiler.Cells.Linux`, `Broiler.Cells.Android`, `Broiler.Cells.WebAssembly` |
| **Key References** | [README.md](README.md), [roadmap.md](docs/roadmap.md), [design.md](docs/design.md), [spreadsheet-file-support.md](docs/spreadsheet-file-support.md), [formula-integration.md](docs/formula-integration.md), [browser-cells.md](docs/browser-cells.md) |

---

## Short Brief

Broiler Cells is the cross-platform spreadsheet application and reusable grid component of the Broiler .NET stack. Built on platform-neutral libraries (`Broiler.Cells.Core`, `Broiler.Cells.Controls`, `Broiler.Cells.UI`) and four platform heads (Windows, Linux, Android, and WebAssembly), it supports bounded 100×100 worksheets with typed editing, same-worksheet formulas, formatting, sorting/filtering, and CSV/XLSX/ODS persistence. It is currently in preview status (`0.1.0-preview.1`) without a completed human review.

---

## Medium Brief

Broiler Cells separates spreadsheet logic (`Broiler.Cells.Core`), reusable grid controls (`Broiler.Cells.Controls`), and shared application chrome (`Broiler.Cells.UI`) from thin Windows, Linux, Android, and WebAssembly heads. Designed both as a standalone spreadsheet app and as an embeddable grid control (including headless/label-free mode), it consumes `Broiler.Documents`, `Broiler.Graphics`, `Broiler.Media`, `Broiler.Input`, `Broiler.UI`, and `Broiler.Hosting.*` packages rather than duplicating low-level rendering or codec code.

Each worksheet operates on a dense 100×100 grid (`A1`–`CV100`) with multi-sheet workbook tabs, typed entry modes (`Auto`, `Text`, `Number`, `Boolean`, `Date`, `Error`, `Formula`), number-format presets, cell appearance (bold/italic/underline, alignment, wrap, foreground/fill/borders), merged cells, conditional formatting, data validation, auto-filter, sorting, auto-fill, find/replace, cell notes, hyperlinks, freeze/split panes, row/column grouping, printing, and PDF/Markdown/HTML export paths. Workbooks open and save across CSV, XLSX, and ODS within `Broiler.Documents` limits; WebAssembly adds IndexedDB draft recovery for the visible sheet. No `HUMAN_REVIEW.md` exists yet, so Broiler Cells remains preview software not cleared for production or untrusted workbooks.

### Highlights

- **Primary capabilities:** Multi-sheet 100×100 grid (`A1`–`CV100`); `CSV`/`XLSX`/`ODS` open & save (+ Markdown table serialization, print & PDF export); typed cells & same-sheet formulas; styling, conditional formatting, validation, sort/filter, freeze/split panes, and auto-fill.
- **Consumers / Audience:** End users on Windows, Linux, Android, and WebAssembly (`broiler-platform.github.io/cell/`); `Broiler.Launcher.Windows` and `Broiler.Launcher.Linux`; `Broiler.Writer` (embeddable `CellGrid` / `CellControl` design target).
- **Key boundaries:** 100×100 max per worksheet (oversized sheets are rejected); same-worksheet formulas only (no cross-sheet references, named ranges, or macros/charts/pivot passthrough); browser recovery persists visible-sheet text only; no `HUMAN_REVIEW.md` yet.

---

## Full Brief

### 1. Overview & Architecture

Broiler Cells is structured into three shared libraries and four platform heads:

- **`Broiler.Cells.Core` (`src/Broiler.Cells.Core`)**: Owns `WorkbookModel`, `SheetModel`, `CellContent`, `CellAppearance`, `CellPosition`, `SheetCalculation`, `AutoFillEngine`, `CellSearchEngine`, `ConditionalFormatEngine`, `DataValidationEngine`, `TableSortEngine`, `WorksheetPrintSetup`, and serializers (`SheetCsvSerializer`, `SheetDocumentSerializer` for XLSX/ODS, `SheetMarkdownSerializer`).
- **`Broiler.Cells.Controls` (`src/Broiler.Cells.Controls`)**: Platform-neutral reusable UI controls (`CellGrid`, `CellControl`, `CellEditLine`) with coordinate headers (`A–CV`, `1–100`), multi-axis/rectangular selection, interactive column/row resizing, freeze/split panes, and events (`CellCommitted`, `ColumnResized`, `RowResized`, `CellHyperlinkNavigated`, `SelectionChanged`).
- **`Broiler.Cells.UI` (`src/Broiler.Cells.UI`)**: Shared `CellsApp` and `CellsView` composing the menu bar, toolbar, formula/cell-edit line, worksheet tabs, status strip, and panels/dialogs (`CellAppearanceDialog`, `ConditionalFormatPanel`, `DataValidationPanel`, `FilterDropdownPopup`, `SortDialog`, `FindReplacePanel`, `NoteEditPanel`, `HyperlinkPanel`, `ValidationPicklistPopup`, `ValidationAlertCard`, `CellsAbout`).
- **Platform Heads**:
  - `Broiler.Cells.Windows`: `WinExe` (`net10.0-windows`), Direct2D rendering, Win32 clipboard, `PublishAot=true` (`win-x64`).
  - `Broiler.Cells.Linux`: `net10.0`, X11/OpenGL rendering and evdev input (`linux-x64`).
  - `Broiler.Cells.Android`: `net10.0-android36.0` (min API 24, `android-arm64` / `android-x64`), Mono build, touch input.
  - `Broiler.Cells.WebAssembly`: `Microsoft.NET.Sdk.WebAssembly` (`net10.0`, `PublishTrimmed=true`), Canvas 2D backend, JS interop, file picker/Blob export, and IndexedDB visible-sheet recovery (`BrowserCellsRecovery`).

### 2. Feature Inventory

| Area / Feature | Status | Details & Notes |
|---|---|---|
| **100×100 Multi-Sheet Workbook** | Implemented | Up to 100×100 cells (`A1`–`CV100`) per worksheet; sheet tabs for selecting, adding, renaming (1–31 chars), and removing sheets. Oversized workbooks fail import without silent truncation. |
| **CSV, XLSX & ODS Persistence** | Implemented | Open/Save across `.csv` (active sheet, RFC 4180), `.xlsx`, and `.ods` (all sheets within `Broiler.Documents` model subset); plus `SheetMarkdownSerializer` and HTML/PDF export commands. Original import paths are protected from overwrite on first Save. |
| **Typed Entry & Number Formats** | Implemented | `Auto`, `Text`, `Number`, `Boolean`, `Date`, `Error`, and `Formula` modes; presets (`General`, integer, decimal, currency, percentage, short/long date, time, datetime, scientific, `@` text) and decimal-place adjustment. |
| **Same-Worksheet Formulas** | Partial | Uses `Broiler.Documents` `FormulaParser` / `TableFormulaEngine` for A1 references, ranges, arithmetic/comparison/concat, and ~30+ functions (`SUM`, `AVERAGE`, `IF`, `ROUND`, `CONCAT`, etc.) with bounded complexity (512 formula cells/sheet). Cross-sheet refs, named ranges, and volatile functions are unsupported. |
| **Appearance & Layout** | Implemented | Bold, italic, underline, alignment, text wrapping, multiline cells, RGB text/fill colors, per-edge solid/dotted/dashed borders, merged cells, column/row drag-resize & AutoFit, freeze panes, horizontal/vertical split panes, and row/column grouping/outlining. |
| **Data Tools & Views** | Implemented | Conditional formatting (`CellIs`, `ContainsText`, `DuplicateValues`, `ColorScale`), data validation (picklists & alerts), AutoFilter dropdowns, A–Z/Z–A & multi-criteria `SortDialog`, `AutoFillEngine`, Find & Replace, cell notes, and cell hyperlinks. |
| **Printing & PDF Export** | Implemented | `WorksheetPrintSetup` (paper size, orientation, margins preset, print gridlines/headings), `PrintDialog` host integration, and `file.export-pdf` command (`Broiler.Documents.Pagination` + `Broiler.Documents.Pdf`). |
| **WebAssembly Recovery & Safety** | Partial | IndexedDB local draft recovery (up to 30 drafts, bundle export/import) with 2 MiB file / 16,384 chars per cell / 250,000 total chars caps. Persists visible-sheet strings only (not formulas, formatting, or extra sheets). |
| **Charts, Pivot Tables, Macros & Cross-Sheet Formulas** | Out of Scope / Planned | Charts, drawings, macros, pivot tables, external links, and XML parts outside the `Broiler.Documents` model are not preserved; cross-sheet formulas and sparse >100×100 grids are planned follow-ups. |

### 3. Surfaces, Formats & Integrations

- **User-facing surfaces:** Standard menu bar (`File`, `Edit`, `Format`, `Data`, `Insert`, `View`, `Window`, `Help`), vector-icon toolbar, `fx` formula/cell-edit line with active-cell indicator, scrollable grid with row/column headers, worksheet tab bar, and side/modal panels.
- **Supported formats:**
  - Read & Write: `.csv`, `.xlsx`, `.ods`
  - Additional Serializers / Exports: Markdown tables (`SheetMarkdownSerializer`), PDF export (`file.export-pdf`), HTML codec reference (`Broiler.Documents.Html`).
  - Unsupported workbook formats: `.xls`, `.xlsm`, `.xltx`, and encrypted workbooks.
- **Platform integration:** Direct2D/Win32 clipboard on Windows; X11/OpenGL/evdev on Linux; Android touch/hosting; WebAssembly HTML5 shell (`wwwroot/`), Canvas 2D, Blob downloads, and IndexedDB storage.

### 4. Dependencies & Ecosystem

- **Depends on (NuGet packages):** `Broiler.Documents` (`Model`, `Csv`, `Xlsx`, `Ods`, `Pagination`, `Pdf`, `Html`), `Broiler.Graphics` (`Windows`, `Linux`, `Linux.OpenGL`, `WebAssembly`), `Broiler.Hosting.*` (`Windows`, `Linux`, `Android`, `WebAssembly`), `Broiler.Input.*`, `Broiler.Media.Image.Managed`, `Broiler.Native.Windows`, and `Broiler.UI.*` (`Standard`, `TabView`, `ScrollView`, `Edit`, `Menu`, `Toolbar`, `PrintDialog`, `ColorDialog`, `FileDialog`, `AboutDialog`, `Dialog`, `Window`, `Label`, `Button`, `Tooltip`).
- **Consumed by:** `Broiler.Launcher.Windows`, `Broiler.Launcher.Linux`, and WebAssembly product releases on `broiler-platform.github.io/cell/`; `Broiler.Cells.Controls` is also designed for potential table/grid embedding in `Broiler.Writer`.

### 5. Security, Quality & Review Posture

- **Trust & safety boundary:** Parses untrusted CSV, XLSX, and ODS inputs; no lossless XML passthrough or security sandbox is claimed, and WebAssembly enforces strict file/cell/character caps before replacing the open sheet. Desktop Save blocks overwriting an imported workbook's original path on initial save to guard against codec feature loss.
- **Verification & test suites:**
  - `tests/Broiler.Cells.Tests` (xUnit v3, `net10.0-windows`): 30 test files covering cell grid/control, selection, resizing, typed cells, formulas, CSV/XLSX/ODS serialization, worksheets, cell appearance, conditional formatting, data validation, auto-fill, auto-filter, sorting, find/replace, grouping/outline, freeze/split panes, notes, hyperlinks, printing/PDF export, browser command routing, and CSV safety.
  - CI (`.github/workflows/ci.yml`): builds Windows, Linux, Android, and WebAssembly heads, runs `Broiler.Cells.Tests` on Windows and Linux, and publishes trimmed WebAssembly artifacts tested in headless browsers.
- **Human review & licensing:** No `HUMAN_REVIEW.md` is present in `Broiler.Cells/`, and no separate `LICENSE` file is committed inside the submodule directory (subject to repository preview terms in the parent Broiler workspace). Remains **Preview** (`0.1.0-preview.1`) and not approved for production or security-critical use.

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
dotnet test Broiler.Cells.Tests.slnx -c Release
```
