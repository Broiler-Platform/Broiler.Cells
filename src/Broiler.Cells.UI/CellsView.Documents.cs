using Broiler.Cells.Core;
using Broiler.Graphics.Geometry;
using Broiler.UI;
using Broiler.UI.Dialog;
using Broiler.UI.FileDialog;
using Broiler.UI.FileDialog.Standard;
using Broiler.UI.Window;

namespace Broiler.Cells.UI;

/// <summary>How an attempt to write the workbook ended.</summary>
public enum SaveOutcome
{
    /// <summary>The file holds everything in the workbook.</summary>
    Saved,

    /// <summary>A file was written that does not hold the whole workbook, which therefore still counts as unsaved.</summary>
    Exported,

    /// <summary>The user decided not to write.</summary>
    Cancelled,

    /// <summary>Nothing usable was written. A file that was there before is unchanged.</summary>
    Failed,
}

/// <summary>Opening, saving and leaving documents. No path through here drops unsaved work without asking.</summary>
public partial class CellsView
{
    private const string ApplicationName = "Broiler Cells";

    private static readonly UiFileDialogFilter[] DocumentFilters =
    [
        new("CSV Files (*.csv)", "*.csv", ".csv"),
        new("Excel Workbooks (*.xlsx)", "*.xlsx", ".xlsx"),
        new("Excel 97–2003 Workbooks (*.xls)", "*.xls", ".xls"),
        new("OpenDocument Spreadsheets (*.ods)", "*.ods", ".ods"),
        new("All Files (*.*)", "*.*", ""),
    ];

    /// <summary>The file a workbook belongs to. Windows that show the same workbook share it.</summary>
    private sealed class DocumentFile
    {
        public string? Path { get; set; }

        /// <summary>A workbook that was opened from here may hold things Cells does not know, so it is never overwritten.</summary>
        public string? ProtectedPath { get; set; }

        /// <summary>Whether a write was started whose result is not known yet.</summary>
        public bool IsBeingWritten { get; set; }

        /// <summary>What waits for that write. Two writes at the same time could mix in one file.</summary>
        public Action? AfterWriting { get; set; }
    }

    private DocumentFile _file = new();
    private bool _isLeaving;

    public string? CurrentFilePath { get => _file.Path; internal set => _file.Path = value; }

    /// <summary>Whether there is work that no file holds yet.</summary>
    public bool IsModified => _workbook.IsModified;

    /// <summary>Whether leaving would ask something first: changes, text that is still being typed, or open entries.</summary>
    public bool HasUnsavedWork => IsModified || _cellControl.IsEditing || Array.Exists(_editors, e => e.HasEdits);

    /// <summary>
    /// Writes the document. The default writes a complete copy next to the destination and then replaces it, so a
    /// failure leaves the old file alone. A host can write elsewhere. It has to read the sheet before it returns, because
    /// the user can go on editing. Nothing counts as saved until the task completes.
    /// </summary>
    public Func<SheetModel, string, Task> DocumentWriter { get; set; } = static (sheet, path) =>
    {
        SheetDocumentSerializer.Save(sheet, path);
        return Task.CompletedTask;
    };

    public void NewDocument()
    {
        if (_fileAction is not null) { _fileAction("new"); return; }
        LeaveDocument("starting a new workbook", ShowEmptyDocument);
    }

    public void CloseDocument()
    {
        if (_fileAction is not null) { _fileAction("close"); return; }
        LeaveDocument("closing the workbook", ShowEmptyDocument);
    }

    /// <summary>Asks the host to end, after unsaved work was dealt with. Hosts call this for every way to close the window.</summary>
    public void ExitApplication()
    {
        if (_fileAction is not null) { _fileAction("exit"); return; }

        // Every workbook that is open in any window counts, and one that is open in two of them counts once.
        LeaveNext([.. _openViews.Where(v => !v.IsDisposed).DistinctBy(v => v._workbook)], 0);

        void LeaveNext(CellsView[] views, int index)
        {
            if (index == views.Length)
                _openViews[0].ExitRequested?.Invoke(_openViews[0], EventArgs.Empty);
            else
                views[index].LeaveDocument("closing Broiler Cells", () => LeaveNext(views, index + 1));
        }
    }

    private void ShowEmptyDocument()
    {
        _file = new DocumentFile();
        SetDocument(new SheetModel(10, 10));
        _cellControl.SelectCell(new CellPosition(0, 0));
        SetStatus("Session only");
        UpdateTitle();
    }

    /// <summary>
    /// The one decision behind New, Open, Close, Exit, the window's close button and Alt+F4. It finishes typing, settles
    /// open panels, and offers to save.
    /// </summary>
    /// <param name="proceed">Runs once nothing would be lost.</param>
    /// <param name="stay">Runs when the document stays open.</param>
    private void LeaveDocument(string purpose, Action proceed, Action? stay = null)
    {
        // A second request while the first is being answered, such as Alt+F4 pressed twice, is the same question.
        if (_isLeaving || IsBehindDialog)
        {
            stay?.Invoke();
            return;
        }

        if (_file.IsBeingWritten)
        {
            SetStatus("Finishing the save first…");
            _isLeaving = true;
            _file.AfterWriting += () =>
            {
                _isLeaving = false;
                LeaveDocument(purpose, proceed, stay);
            };
            return;
        }

        if (!TryFinishEdits())
        {
            stay?.Invoke();
            return;
        }

        SettlePanels(() =>
        {
            if (!IsModified)
            {
                proceed();
                return;
            }

            if (!TryGetDialogOwner(out var owner))
            {
                SetStatus($"Not continued: save or discard your changes before {purpose}.");
                stay?.Invoke();
                return;
            }

            _isLeaving = true;
            string name = _file.Path is { } path ? $"“{Path.GetFileName(path)}”" : "this workbook";
            Ask(owner, "Unsaved changes", $"Save your changes to {name} before {purpose}?",
            [
                ("Save", () => SaveWorkbook(outcome =>
                {
                    _isLeaving = false;
                    if (outcome == SaveOutcome.Saved && !IsModified)
                        proceed();
                    else
                        stay?.Invoke();
                })),
                ("Discard", () =>
                {
                    _isLeaving = false;
                    proceed();
                }),
                ("Cancel", () =>
                {
                    _isLeaving = false;
                    stay?.Invoke();
                }),
            ]);
        }, stay: stay);
    }

    public void SaveDocument()
    {
        if (_fileAction is not null) { _fileAction("export"); return; }
        SaveWorkbook(null);
    }

    private void SaveWorkbook(Action<SaveOutcome>? completed)
    {
        if (!TryFinishEdits())
            completed?.Invoke(SaveOutcome.Failed);
        else if (_file.Path is { } path && !IsProtected(path))
            CheckAndWrite(path, completed);
        else
            ShowSaveDialog(null, completed);
    }

    /// <returns>Whether a file was written.</returns>
    public Task<bool> SaveDocumentAsAsync()
    {
        if (_fileAction is not null) { _fileAction("export-as"); return Task.FromResult(false); }
        if (!TryFinishEdits())
            return Task.FromResult(false);

        // The task ends when the file is written, not when its name was chosen.
        var written = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        ShowSaveDialog(null, outcome => written.TrySetResult(outcome is SaveOutcome.Saved or SaveOutcome.Exported));
        return written.Task;
    }

    private void ShowSaveDialog(string? extension, Action<SaveOutcome>? completed)
    {
        if (!TryGetDialogOwner(out var owner))
        {
            completed?.Invoke(SaveOutcome.Cancelled);
            return;
        }

        string name = SuggestFileName(extension);
        var dialog = new StandardFileDialog
        {
            Title = "Save As",
            Mode = UiFileDialogMode.Save,
            DefaultExtension = Path.GetExtension(name),
            FileName = name,
        };
        dialog.SetFileTypeFilters(DocumentFilters, FilterFor(name));
        ShowFileDialog(dialog, owner, path =>
        {
            if (path is null)
                completed?.Invoke(SaveOutcome.Cancelled);
            else
                ConfirmReplacement(path, completed);
        });
    }

    /// <summary>Proposes a name whose format holds the workbook, and never the file that must not be overwritten.</summary>
    private string SuggestFileName(string? extension)
    {
        string name = _file.Path is { } path ? Path.GetFileName(path) : "Spreadsheet";
        extension ??= Path.GetExtension(name) is { Length: > 0 } current ? current : ".csv";
        if (FormatOmissions.Find(_cellControl.Sheet, "x" + extension).Any(o => !o.IsLayout))
            extension = ".xlsx";
        string stem = Path.GetFileNameWithoutExtension(name);
        return stem + (_file.ProtectedPath is not null && IsProtected(_file.Path) ? " (edited)" : string.Empty) + extension;
    }

    private static int FilterFor(string name)
    {
        int index = Array.FindIndex(DocumentFilters, f => f.DefaultExtension.Length > 0 && name.EndsWith(f.DefaultExtension, StringComparison.OrdinalIgnoreCase));
        return index < 0 ? DocumentFilters.Length - 1 : index;
    }

    private void ConfirmReplacement(string path, Action<SaveOutcome>? completed)
    {
        if (!File.Exists(path) || IsSamePath(path, _file.Path) || !TryGetDialogOwner(out var owner))
        {
            CheckAndWrite(path, completed);
            return;
        }

        Ask(owner, "Replace file?", $"“{Path.GetFileName(path)}” already exists in this folder. Replacing it cannot be undone.",
        [
            ("Replace", () => CheckAndWrite(path, completed)),
            ("Choose another name", () => ShowSaveDialog(Path.GetExtension(path), completed)),
            ("Cancel", () => completed?.Invoke(SaveOutcome.Cancelled)),
        ], preferLast: true);
    }

    /// <summary>Compares the workbook with what the format can hold, before anything is written.</summary>
    private void CheckAndWrite(string path, Action<SaveOutcome>? completed)
    {
        if (IsProtected(path))
        {
            ReportFailure($"“{Path.GetFileName(path)}” was not changed",
                "Cells may not know everything in a workbook that was made elsewhere, so it does not overwrite the original. Save your work under another name.",
                ("Save as…", () => ShowSaveDialog(null, null)));
            completed?.Invoke(SaveOutcome.Failed);
            return;
        }

        // HTML, PDF and Markdown files are made from the workbook but cannot be turned back into it.
        if (!FormatOmissions.CanHoldDocument(path))
        {
            Write(path, holdsWorkbook: false, completed);
            return;
        }

        var omissions = FormatOmissions.Find(_cellControl.Sheet, path).Where(o => !o.IsLayout).ToArray();
        if (omissions.Length == 0)
        {
            Write(path, holdsWorkbook: true, completed);
            return;
        }

        if (!TryGetDialogOwner(out var owner))
        {
            // Nobody can agree to a partial file, so none is written.
            SetStatus($"Not saved: “{Path.GetFileName(path)}” cannot hold {FormatOmissions.Describe(omissions)}.");
            completed?.Invoke(SaveOutcome.Failed);
            return;
        }

        string active = _workbook.SelectedSheet.Name;
        string format = Path.GetExtension(path).TrimStart('.').ToUpperInvariant();
        string explanation = FormatOmissions.IsTextOnly(path)
            ? $"A {format} file holds the text of one worksheet. Only “{active}” would be written to “{Path.GetFileName(path)}”. Left out: "
            : $"“{Path.GetFileName(path)}” cannot hold everything in this workbook. Left out: ";
        (string, Action) asWorkbook = ("Save workbook as XLSX…", () => ShowSaveDialog(".xlsx", completed));
        (string, Action) export = (FormatOmissions.IsTextOnly(path) ? $"Export “{active}” as {format}" : $"Export as {format}", () => Write(path, holdsWorkbook: false, completed));
        (string, Action) cancel = ("Cancel", () => completed?.Invoke(SaveOutcome.Cancelled));

        // Some writers refuse an incomplete export altogether, so it is not offered.
        bool canExport = !Array.Exists(omissions, o => o.StopsExport);
        Ask(owner, "This format leaves work out", explanation + FormatOmissions.Describe(omissions) + ".",
            canExport ? [asWorkbook, export, cancel] : [asWorkbook, cancel]);
    }

    private void Write(string path, bool holdsWorkbook, Action<SaveOutcome>? completed)
    {
        if (_file.IsBeingWritten)
        {
            _file.AfterWriting += () => Write(path, holdsWorkbook, completed);
            return;
        }

        // Note what is being written. Edits made before the write completes are not in the file.
        var (workbook, file, worksheet) = (_workbook, _file, _workbook.SelectedSheet.Name);
        var (revision, omissions) = (workbook.History.Revision, FormatOmissions.Find(_cellControl.Sheet, path));
        file.IsBeingWritten = true;
        Task writing;
        try
        {
            writing = DocumentWriter(_cellControl.Sheet, path);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            writing = Task.FromException(error);
        }

        if (writing.IsCompleted)
        {
            Finish();
            return;
        }

        SetStatus($"Saving {Path.GetFileName(path)}…");
        writing.ContinueWith(_ => RunOnUiThread(Finish), TaskScheduler.Default);

        void Finish()
        {
            file.IsBeingWritten = false;
            var outcome = Report();
            completed?.Invoke(outcome);
            var waiting = file.AfterWriting;
            file.AfterWriting = null;
            waiting?.Invoke();
        }

        SaveOutcome Report()
        {
            string name = Path.GetFileName(path);
            if (!writing.IsCompletedSuccessfully)
            {
                string reason = writing.Exception?.GetBaseException().Message ?? "The write was cancelled.";
                ReportFailure($"Could not save “{name}”", $"{reason} Your changes are still here, and an existing file was not changed.",
                    ("Save as…", () => ShowSaveDialog(null, null)));
                return SaveOutcome.Failed;
            }

            if (holdsWorkbook)
            {
                file.Path = path;
                workbook.History.MarkSaved(revision);
                SetStatus($"Saved: {name}{DescribeFormat(path, omissions)}");
                UpdateTitle();
                return SaveOutcome.Saved;
            }

            SetStatus((FormatOmissions.IsTextOnly(path) ? $"Exported “{worksheet}” to {name}." : $"Exported {name}.")
                + (workbook.IsModified ? " The workbook itself is not saved." : string.Empty));
            return SaveOutcome.Exported;
        }
    }

    private static string DescribeFormat(string path, IReadOnlyList<FormatOmission> omissions)
    {
        string layout = string.Join(", ", omissions.Where(o => o.IsLayout).Select(o => o.Content));
        string format = Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".csv" or ".tsv" => "cell text only",
            ".xls" => "Excel 97–2003 workbook",
            _ => string.Empty,
        };
        string note = layout.Length == 0 ? format : $"{format}; not kept: {layout}".TrimStart(';', ' ');
        return note.Length == 0 ? string.Empty : $" ({note})";
    }

    /// <summary>
    /// Writes at once, without questions, for hosts and tests. Like every other way to save, it only counts as saved when
    /// the format holds the whole workbook.
    /// </summary>
    public SaveOutcome Save(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (IsProtected(path))
            throw new InvalidDataException("Basic workbook editing cannot overwrite the imported original. Choose a new filename with Save As.");
        CommitWorksheetEdit();

        long revision = _workbook.History.Revision;
        var omissions = FormatOmissions.Find(_cellControl.Sheet, path);
        SheetDocumentSerializer.Save(_cellControl.Sheet, path);
        if (!FormatOmissions.CanHoldDocument(path) || omissions.Any(o => !o.IsLayout))
        {
            SetStatus($"Exported: {Path.GetFileName(path)}." + (IsModified ? " The workbook itself is not saved." : string.Empty));
            return SaveOutcome.Exported;
        }

        _file.Path = path;
        _workbook.History.MarkSaved(revision);
        SetStatus($"Saved: {Path.GetFileName(path)}{DescribeFormat(path, omissions)}");
        UpdateTitle();
        return SaveOutcome.Saved;
    }

    /// <returns>Whether another document was opened.</returns>
    public Task<bool> OpenDocumentAsync()
    {
        if (_fileAction is not null) { _fileAction("open"); return Task.FromResult(false); }
        if (OwnerWindow is null)
            return Task.FromResult(false);

        var opened = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        LeaveDocument("opening another workbook", () =>
        {
            if (!TryGetDialogOwner(out var owner))
            {
                opened.TrySetResult(false);
                return;
            }

            var dialog = new StandardFileDialog { Title = "Open", Mode = UiFileDialogMode.Open, DefaultExtension = ".csv" };
            dialog.SetFileTypeFilters(DocumentFilters, DocumentFilters.Length - 1);
            ShowFileDialog(dialog, owner, path => opened.TrySetResult(path is not null && TryLoad(path)));
        }, stay: () => opened.TrySetResult(false));
        return opened.Task;
    }

    private bool TryLoad(string path)
    {
        try
        {
            if (!File.Exists(path))
                throw new FileNotFoundException("There is no file with this name.");
            Load(path);
            return true;
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            ReportFailure($"Could not open “{Path.GetFileName(path)}”", $"{error.Message} The workbook you had open is unchanged.", null);
            return false;
        }
    }

    /// <summary>Opens a file at once. The current workbook is only replaced after the file was read completely.</summary>
    public void Load(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        SheetModel sheet = SheetDocumentSerializer.Load(path);
        _file = new DocumentFile { Path = path, ProtectedPath = SheetDocumentSerializer.IsWorkbook(path) ? Path.GetFullPath(path) : null };
        SetDocument(sheet);
        _cellControl.SelectCell(new CellPosition(0, 0));
        SetStatus(string.IsNullOrEmpty(sheet.ImportNotice) ? Path.GetFileName(path) : sheet.ImportNotice);
        UpdateTitle();
    }

    /// <returns>Whether a PDF file was written.</returns>
    public Task<bool> ExportPdfAsync()
    {
        if (!TryFinishEdits() || !TryGetDialogOwner(out var owner))
            return Task.FromResult(false);

        var exported = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var dialog = new StandardFileDialog
        {
            Mode = UiFileDialogMode.Save, // This also sets a title.
            Title = "Export as PDF",
            DefaultExtension = ".pdf",
            FileName = Path.ChangeExtension(Path.GetFileName(_file.Path) ?? "Spreadsheet", ".pdf"),
        };
        dialog.SetFileTypeFilters([new("PDF Document (*.pdf)", "*.pdf", ".pdf"), new("All Files (*.*)", "*.*", "")]);
        ShowFileDialog(dialog, owner, path =>
        {
            if (path is null)
                exported.TrySetResult(false);
            else
                ConfirmReplacement(path, outcome => exported.TrySetResult(outcome == SaveOutcome.Exported));
        });
        return exported.Task;
    }

    /// <summary>Shows a file dialog and hands over the chosen path, or null when there is none.</summary>
    private void ShowFileDialog(StandardFileDialog dialog, UiWindow owner, Action<string?> chosen)
    {
        dialog.ResultCompleted += (_, e) =>
        {
            string? path = e.Result.Kind == UiDialogResultKind.Accepted && !string.IsNullOrWhiteSpace(e.Result.Value) ? e.Result.Value : null;
            if (dialog.IsBrokenOut && owner.Session is { } session)
                session.Dispatcher.Post(() => chosen(path));
            else
                chosen(path);
        };
        DialogNames.Add(dialog);
        _ = dialog.ShowModal(owner);

        // Typing replaces a suggested name and keeps its type.
        dialog.FileNameEdit.Focus();
        dialog.FileNameEdit.SetSelection(0, Path.GetFileNameWithoutExtension(dialog.FileNameEdit.Text).Length);
        KeepDialogFocus(dialog);
    }

    private void Ask(UiWindow owner, string title, string question, (string Text, Action Run)[] answers, bool preferLast = false)
    {
        // An answer goes on with a command, and is as well protected as any other command.
        (string, Action)[] commands = [.. answers.Select(a => (a.Text, (Action)(() => RunCommand(a.Run))))];
        KeepDialogFocus(CellsPrompt.Ask(owner, GetViewport(), title, question, commands, preferLast));
    }

    /// <summary>
    /// Puts the focus into the dialog and keeps it there. A menu gives the focus back after its command ran, which would
    /// take it away from the dialog.
    /// </summary>
    private void KeepDialogFocus(UiDialog dialog)
    {
        CellsKeys.FocusFirst(dialog);
        if (dialog.Session != Session)
            dialog.Session?.InputDispatched += new HighlightSpeech().OnInputDispatched; // A window of its own.
        else if (IsRunningFromMenu)
            _dialogFocus = dialog.Session?.FocusedElement;
    }

    /// <summary>Whether a modal dialog is waiting for an answer, here or in a window of its own.</summary>
    private bool IsBehindDialog => OwnerWindow?.Session is { } session && (session.ModalElement is not null || session.IsBlockedByExternalModal);

    private bool TryGetDialogOwner([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out UiWindow? owner)
    {
        owner = OwnerWindow is { IsClosed: false, IsDisposed: false, Session: not null } window ? window : null;
        if (owner is null)
            return false;

        // A dialog gives the focus back to where it was. That should be the sheet, and not the menu it was opened from.
        _cellControl.Grid.KeyboardTarget.Focus();
        return true;
    }

    private BSize GetViewport() => ViewportProvider?.Invoke()
        ?? (OwnerWindow is { Bounds: { Width: > 0, Height: > 0 } bounds } ? bounds.Size : new BSize(800, 600));

    private static bool IsSamePath(string? first, string? second) =>
        first is not null && second is not null && string.Equals(Path.GetFullPath(first), Path.GetFullPath(second),
            // Where file names differ by capital letters, these are two files.
            OperatingSystem.IsLinux() || OperatingSystem.IsAndroid() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);

    private bool IsProtected(string? path) => IsSamePath(path, _file.ProtectedPath);

    private void RunOnUiThread(Action action)
    {
        if (Session?.Dispatcher is { } dispatcher)
            dispatcher.Post(action);
        else
            action();
    }

    /// <summary>The window title: the file, and a mark while it does not hold the latest changes.</summary>
    public string WindowTitle =>
        ApplicationName + (_file.Path is { } path ? " - " + Path.GetFileName(path) : string.Empty) + (IsModified ? " *" : string.Empty);

    private void UpdateTitle()
    {
        // A host that handles files itself also knows better what its title should say.
        if (_fileAction is null)
            TitleChanged?.Invoke(this, WindowTitle);
        _unsaved.Visibility = IsModified && _fileAction is null ? UiVisibility.Visible : UiVisibility.Collapsed;
        Invalidate(UiInvalidationKind.Measure | UiInvalidationKind.Arrange | UiInvalidationKind.Render);
    }
}
