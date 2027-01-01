# Cells formula integration

## Assessment of Broiler.Documents

The published Documents preview.29 model contains `FormulaParser`,
`TableFormulaEngine.Evaluate`, dependency extraction, dependency ordering,
cycle/error propagation and typed results. It is sufficient for a bounded formula
implementation. Cells uses that engine rather than implementing a second evaluator.

References to other worksheets of the same workbook, such as `Sheet2!A1` or
`SUM(Sheet2!A1:A2)`, calculate too. Named ranges, external references and a full
Excel/ODF function library require further work. Valid expressions outside this
subset can therefore report an error in Cells while working in Excel or LibreOffice.

## Behavior

- Choose **Formula** in the entry mode list next to the formula bar and start with
  `=`. Auto/Text remain literal even when text begins with `=`. After you typed an
  expression in Auto mode, **Calculate as formula** appears next to the list and
  calculates just that cell. Pasted or imported text is never offered for calculation,
  and a leading apostrophe or the Text mode says that text is meant.
- The cell and the formula bar show the same draft while you type. Enter commits it
  once, and Escape drops it in both places. Afterwards the grid shows the calculated
  value and the formula bar shows the expression.
- Value/formula changes invalidate the sheet cache. The next display/read/export
  rebuilds the dependency graph and recalculates the sheet in dependency order.
  This is full-sheet invalidation, not fine-grained incremental recalculation.
- Imported cached results are not trusted. Supported formulas are recalculated;
  unsupported/invalid formulas receive an explicit error rather than retaining a
  stale answer. Source formula strings are retained for editing/export.
- **Recalculate** in the toolbar, or F9, refreshes every worksheet. Inactive worksheets
  otherwise calculate lazily when inspected, selected or exported.
- Adding, renaming and removing worksheets recalculates all of them. A reference to a
  worksheet that no longer has this name shows `#REF!`. Undo brings the result back.
- Formula errors appear in cells. The footer reports them when they appear, change or
  are resolved. The public model exposes `FormulaIssues` and `FormulaDependencies`.
- The example workbook of a new window holds numbers in B2 and B3, so
  `=SUM(B2:B3)` gives 16.
- XLSX/ODS export retains the expression and current cached value/error. XLSX
  caches map internal cycle/syntax error tokens to standard `#REF!`/`#VALUE!`
  tokens for compatibility; formula source remains unchanged. Other applications
  may recalculate with their own broader semantics.

## Supported base

The owner supports arithmetic/comparison/concatenation expressions, A1 references,
cell ranges, and functions including SUM, AVERAGE/AVG, COUNT, COUNTA, MIN, MAX,
PRODUCT, MEDIAN, IF, ABS, ROUND, INT, TRUNC, MOD, SQRT, POWER, SIGN, AND, OR, NOT,
ISNUMBER, ISTEXT, ISBLANK, ISERROR, CONCAT/CONCATENATE, LEN, UPPER, LOWER and TRIM.
Semantics are those of Documents' table evaluator; this is not a claim of complete
Excel or LibreOffice compatibility. Existing string cells remain strings: use typed
Number entry when a numeric precedent is intended.

Unknown functions/names and unsupported syntax are diagnosed. Renaming/removing sheets
does not rewrite formula references. A cycle that runs over several worksheets is not
reported and can show an old value. Volatile functions, dynamic arrays, named ranges, tables'
structured references, workbook references and recalculation of external data are
not supported by this integration.

## Calculation limits

The grid remains 100×100, and every cell may hold a formula. Calculation accepts at most
1,024 characters per formula, 64 levels of parenthesis nesting, 128 operator/argument
separator characters, dependency paths of 128 formula cells, and 5,000,000 extracted
dependencies per sheet. Complexity checks are conservative, including punctuation
inside strings. Over-budget formulas, or the formula set for a sheet-wide budget,
receive `#NUM!` with a limit diagnostic. These checks run before the recursive owner
evaluator; cycles within the limits are handled by the owner as cycle errors.

## Remaining work

1. Make the dependency graph workbook-aware, so that cycles across worksheets are
   reported, and rewrite references when a worksheet is renamed.
2. Add broader spreadsheet conformance fixtures and unsupported-function reporting
   beyond the generic owner error codes.
3. Consider fine-grained recalculation, cancellation and larger-grid resource budgets
   when the dense 100×100 model is replaced.
4. Browser recovery remains a visible-sheet text snapshot; it cannot restore formula
   source or typed workbook data. Use XLSX/ODS exports as workbook backups.

Tests cover arithmetic/ranges/functions, dependency changes, cycles and recovery,
complexity limits, stale imported caches, literal text, and recalculated XLSX/ODS
round trips. Visual desktop/browser checks and external application interoperability
remain manual checks.
