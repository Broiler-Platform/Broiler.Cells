using Broiler.Graphics.Geometry;
using Broiler.Graphics.RenderList;
using Broiler.Graphics.Text;
using Broiler.UI;
using Broiler.UI.Button.Standard;
using Broiler.UI.Edit.Standard;

namespace Broiler.Cells.UI;

/// <summary>Where everything goes, the keyboard shortcuts, and the way the focus travels.</summary>
public partial class CellsView
{
    private const double ControlHeight = 28;
    private const double FooterHeight = 24;
    private const double SheetBarHeight = 34;

    /// <summary>
    /// From this width on the formula bar and the format controls share a line, which leaves another row for the sheet.
    /// </summary>
    private const double SharedLineWidth = 940;

    /// <summary>Below this width renaming and removing a worksheet move into the worksheet menu.</summary>
    private const double CompactSheetBarWidth = 760;

    /// <summary>Below this width the entry mode and the number format take a line each.</summary>
    private const double StackedFormatWidth = 560;

    /// <summary>The room for the column headers, two rows and the scrollbar. Everything but the formula bar gives way to it.</summary>
    private const double LowSheetHeight = 100;

    /// <summary>Whether the last layout had to leave something out.</summary>
    private bool _isLow;

    private double _toolbarWidth = -1;
    private StandardButton? _toolbarStop;

    protected override BSize MeasureCore(BSize availableSize)
    {
        // The view fills its window. Its parts are measured while they are placed, because most of them only get their
        // size from the room that is left.
        return new BSize(
            double.IsInfinity(availableSize.Width) ? 1000 : Math.Max(0, availableSize.Width),
            double.IsInfinity(availableSize.Height) ? 600 : Math.Max(0, availableSize.Height));
    }

    protected override void ArrangeCore(BRect finalRect)
    {
        double left = finalRect.Left, width = finalRect.Width;
        double y = finalRect.Top;
        UpdateToggles(); // A theme that was just applied colored all buttons alike.

        double line = _cellEditLine.PreferredHeight, menuHeight = _menu.MenuBarHeight, toolbarHeight = _toolbar.PreferredSize.Height;
        double entry = ArrangeEntryControls(0, 0, arrange: false);
        bool isShared = width >= SharedLineWidth;
        bool isStacked = width < StackedFormatWidth || entry + 12 + 320 > width - 16;
        double formatHeight = isShared ? 0 : (ControlHeight + 4) * (isStacked ? 2 : 1);
        double room = finalRect.Height - menuHeight - toolbarHeight - line - 6 - formatHeight - SheetBarHeight - FooterHeight;
        _isLow = room < LowSheetHeight;
        bool showsFormats = isShared || Keep(formatHeight, _entryMode.Element, _applyValueButton, _calculateButton, _preset.Element, _numberFormat, _applyFormatButton);
        bool showsSheetBar = Keep(SheetBarHeight + FooterHeight, _sheetTabs, _sheetName, _previousSheet, _nextSheet, _addSheet, _renameSheet, _removeSheet,
            _sheetActions, _address, _status, _readStatus, _unsaved);

        if (Keep(toolbarHeight + menuHeight, _menu, _toolbar))
        {
            Place(_menu, new BRect(left, y, width, menuHeight));
            y += menuHeight;
            ArrangeToolbar(new BRect(left, y, width, toolbarHeight));
            y += toolbarHeight;
        }

        double panelTop = Math.Min(y, finalRect.Top + menuHeight);

        // The formula bar and the format controls.
        if (isShared && showsFormats)
        {
            double controls = entry + 12 + FormatControlsWidth;
            Place(_cellEditLine, new BRect(left + 8, y + 2, width - 16 - controls - 8, line));
            double x = finalRect.Right - 8 - controls;
            x += ArrangeEntryControls(x, y + 2 + (line - ControlHeight) / 2, arrange: true) + 12;
            ArrangeFormatControls(x, y + 2 + (line - ControlHeight) / 2, FormatControlsWidth);
            y += line + 6;
        }
        else
        {
            Place(_cellEditLine, new BRect(left + 8, y + 2, Math.Max(0, width - 16), line));
            y += line + 4;
            if (showsFormats)
            {
                ArrangeEntryControls(left + 8, y, arrange: true);
                if (isStacked)
                    y += ControlHeight + 4;
                double x = isStacked ? left + 8 : left + 8 + entry + 12;
                ArrangeFormatControls(x, y, Math.Min(FormatControlsWidth, finalRect.Right - 8 - x));
                y += ControlHeight + 4;
            }
        }

        double footerTop = finalRect.Bottom, sheetBottom = finalRect.Bottom;
        if (showsSheetBar)
        {
            footerTop -= FooterHeight;
            double sheetBarTop = Math.Max(y, footerTop - SheetBarHeight);
            ArrangeSheetBar(new BRect(left, sheetBarTop, width, SheetBarHeight));
            ArrangeFooter(new BRect(left, footerTop, width, FooterHeight));
            sheetBottom = sheetBarTop - 4;
        }

        Place(_cellControl, new BRect(left + 8, y, Math.Max(0, width - 16), Math.Max(0, sheetBottom - y)));
        ArrangePanels(new BRect(left, panelTop, width, Math.Max(0, finalRect.Bottom - panelTop)), y, footerTop);

        // Only now it is known what fits into the window.
        KeepFocusVisible();

        // Above the keyboard of a phone there can be hardly any height. Then the parts that typing does not need give way to
        // the cells, one after the other. A part with the focus stays, or comes back when it gets the focus.
        bool Keep(double height, params UiElement[] parts)
        {
            if (room >= LowSheetHeight || parts.Any(part => part.ContainsFocus()))
                return true;
            room += height;
            foreach (var part in parts)
                Place(part, new BRect(left, finalRect.Bottom + 1000, 0, 0)); // Outside, because some draw even without a size.
            return false;
        }
    }

    private static void Place(UiElement element, BRect bounds)
    {
        element.Measure(bounds.Size);
        element.Arrange(bounds);
    }

    /// <summary>Places the entry mode and the button next to it, and returns the width they take.</summary>
    private double ArrangeEntryControls(double x, double y, bool arrange)
    {
        const double modeWidth = 104;

        // Calculating an expression is the more useful offer while there is one, so it takes the place of the other button.
        bool offers = _calculateButton.Visibility == UiVisibility.Visible;
        double actionWidth = offers ? 140 : 88;
        if (arrange)
        {
            var mode = new BRect(x, y, modeWidth, ControlHeight);
            _entryMode.Element.Measure(mode.Size);
            _entryMode.Arrange(mode);
            _applyValueButton.Visibility = offers ? UiVisibility.Collapsed : UiVisibility.Visible;
            Place(offers ? _calculateButton : _applyValueButton, new BRect(x + modeWidth + 4, y, actionWidth, ControlHeight));
        }

        return modeWidth + 4 + actionWidth;
    }

    private const double FormatControlsWidth = 116 + 4 + 104 + 4 + 92;

    private void ArrangeFormatControls(double x, double y, double width)
    {
        // The code is the only part that can do with less.
        double code = Math.Max(40, width - (FormatControlsWidth - 104));
        var preset = new BRect(x, y, 116, ControlHeight);
        _preset.Element.Measure(preset.Size);
        _preset.Arrange(preset);
        Place(_numberFormat, new BRect(x + 120, y, code, ControlHeight));
        Place(_applyFormatButton, new BRect(x + 124 + code, y, 92, ControlHeight));
    }

    private void ArrangeSheetBar(BRect bar)
    {
        bool isCompact = bar.Width < CompactSheetBarWidth;
        _renameSheet.Visibility = _removeSheet.Visibility = isCompact ? UiVisibility.Collapsed : UiVisibility.Visible;
        _sheetActions.Visibility = isCompact ? UiVisibility.Visible : UiVisibility.Collapsed;

        Place(_previousSheet, new BRect(bar.Left + 8, bar.Top, 24, ControlHeight));
        Place(_nextSheet, new BRect(bar.Left + 32, bar.Top, 24, ControlHeight));
        double actions = isCompact ? 30 + 2 + 30 : 30 + 2 + 70 + 2 + 120;
        double tabsWidth = Math.Max(0, bar.Width - 56 - 4 - actions - 8);

        if (_tabsWidth != tabsWidth)
        {
            _tabsWidth = tabsWidth;
            RefreshWorksheetTabs();
        }

        var tabs = new BRect(bar.Left + 56, bar.Top, tabsWidth, 32);
        Place(_sheetTabs, tabs);
        if (IsRenamingWorksheet)
        {
            // The field covers the tab it renames, and is wide enough to type in.
            var tab = _sheetTabs.SelectedIndex >= 0 ? _sheetTabs.GetTabHeaderBounds(_sheetTabs.SelectedIndex) : tabs;
            double width = Math.Min(Math.Max(160, tab.Width), tabs.Width);
            Place(_sheetName, new BRect(Math.Max(tabs.Left, Math.Min(tab.Left, tabs.Right - width)), bar.Top, width, ControlHeight));
        }

        double x = tabs.Right + 4;
        Place(_addSheet, new BRect(x, bar.Top, 30, ControlHeight));
        x += 32;
        if (isCompact)
        {
            Place(_sheetActions, new BRect(x, bar.Top, 30, ControlHeight));
        }
        else
        {
            Place(_renameSheet, new BRect(x, bar.Top, 70, ControlHeight));
            Place(_removeSheet, new BRect(x + 72, bar.Top, 120, ControlHeight));
        }

        // The menu has no place of its own. It opens at whatever it was asked for.
        Place(_worksheetMenu, new BRect(x, bar.Top, 0, 0));
    }

    /// <summary>
    /// Places the toolbar. Buttons that do not fit go to its drop-down, where they show what they do in words, because an
    /// icon without its neighbors is hard to recognize.
    /// </summary>
    private void ArrangeToolbar(BRect bounds)
    {
        if (_toolbarWidth != bounds.Width)
        {
            _toolbarWidth = bounds.Width;
            foreach (var (button, icon) in _toolIcons)
                ShowIcon(button, icon);
            Place(_toolbar, bounds);

            var hidden = _toolbar.OverflowItems.OfType<StandardButton>().Where(_toolIcons.ContainsKey).ToArray();
            double width = hidden.Select(b => MeasureLabel(b)).DefaultIfEmpty(0).Max();
            foreach (var button in hidden)
                ShowLabel(button, _toolIcons[button], width);
        }

        Place(_toolbar, bounds);

        void ShowIcon(StandardButton button, Action<BRenderList, BRect, Broiler.Graphics.Color.BColor> icon)
        {
            button.PreferredSize = new BSize(ToolExtent, ToolExtent);
            button.IconExtent = ToolIconExtent;
            button.IconPainter = icon;
        }

        void ShowLabel(StandardButton button, Action<BRenderList, BRect, Broiler.Graphics.Color.BColor> icon, double width)
        {
            // The toolkit draws an icon or a caption. This draws both, and the shortcut at the end, around the square in
            // the middle of the button that it reserves for the icon.
            button.PreferredSize = new BSize(width, ToolExtent);
            button.IconPainter = (list, box, color) =>
            {
                double left = button.Bounds.Left + 8;
                icon(list, new BRect(left, box.Top, box.Width, box.Height), color);
                var (name, shortcut) = SplitTip(button.ToolTipText);
                double top = button.Bounds.Top + (button.Bounds.Height - BTextMeasurer.Measure(name, OverflowFont).Size.Height) / 2;
                list.DrawText(new BTextRun(name, OverflowFont, color), new BPoint(left + box.Width + 8, top));
                if (shortcut.Length > 0)
                {
                    double end = BTextMeasurer.MeasureAdvance(shortcut, OverflowFont);
                    list.DrawText(new BTextRun(shortcut, OverflowFont, button.IsEnabled ? CellsPalette.Muted : color), new BPoint(button.Bounds.Right - 8 - end, top));
                }
            };
        }
    }

    private static readonly BFontStyle OverflowFont = new("Segoe UI", 12);
    private double ToolExtent => _compactMode ? 40 : 30;
    private double ToolIconExtent => _compactMode ? 22 : 16;

    private double MeasureLabel(StandardButton button)
    {
        var (name, shortcut) = SplitTip(button.ToolTipText);
        double text = BTextMeasurer.MeasureAdvance(name, OverflowFont);
        return 8 + ToolIconExtent + 8 + text + (shortcut.Length > 0 ? 20 + BTextMeasurer.MeasureAdvance(shortcut, OverflowFont) : 0) + 10;
    }

    /// <summary>Separates what a button does from the shortcut in parentheses at the end of its tip.</summary>
    private static (string Name, string Shortcut) SplitTip(string tip) =>
        tip.EndsWith(')') && tip.LastIndexOf(" (", StringComparison.Ordinal) is > 0 and var start ? (tip[..start], tip[(start + 2)..^1]) : (tip, string.Empty);

    protected override void RenderCore(UiRenderContext context)
    {
        context.RenderList.PushClip(Bounds);
        context.RenderList.FillRect(Bounds, Canvas);
        base.RenderCore(context);

        // The menu bar does not show that it has the focus until it is open. Mark the menu that would open.
        if (Session is { IsFocusVisible: true } session && session.FocusedElement == _menu && !_menu.IsOpen && _menu.TopLevelBounds.Count > 0)
        {
            int next = _menu.SelectedPath.Count > 0 ? Math.Min(_menu.SelectedPath[0], _menu.TopLevelBounds.Count - 1) : 0;
            var item = _menu.TopLevelBounds[next];
            context.RenderList.StrokeRect(new BRect(item.X + 2, item.Y + 2, item.Width - 4, item.Height - 4), CellsPalette.Accent, 2);
        }

        context.RenderList.PopClip();
    }

    private enum ShortcutScope
    {
        /// <summary>Works wherever the focus is.</summary>
        Everywhere,

        /// <summary>Changes the selected cells, so it does nothing while the focus is in a panel or a text field of its own.</summary>
        Sheet,

        /// <summary>Has its own meaning in every text field, the cell editor and the formula bar included.</summary>
        NotWhileTyping,
    }

    private static readonly (int Key, string Name, bool Control, bool Shift, bool Alt, string Command, ShortcutScope Scope)[] Shortcuts =
    [
        ('N', "N", true, false, false, "file.new", ShortcutScope.Everywhere),
        ('O', "O", true, false, false, "file.open", ShortcutScope.Everywhere),
        ('S', "S", true, false, false, "file.save", ShortcutScope.Everywhere),
        ('S', "S", true, true, false, "file.save-as", ShortcutScope.Everywhere),
        ('P', "P", true, false, false, "file.print", ShortcutScope.Everywhere),
        ('W', "W", true, false, false, "file.close", ShortcutScope.Everywhere),
        ('F', "F", true, false, false, "edit.find", ShortcutScope.Everywhere),
        ('H', "H", true, false, false, "edit.replace", ShortcutScope.Everywhere),
        (CellsKeys.F3, "F3", false, false, false, "edit.find-next", ShortcutScope.Everywhere),
        (CellsKeys.F3, "F3", false, true, false, "edit.find-previous", ShortcutScope.Everywhere),
        (CellsKeys.F9, "F9", false, false, false, "data.recalculate", ShortcutScope.Everywhere),
        (CellsKeys.PageUp, "PageUp", true, false, false, "worksheet.previous", ShortcutScope.Everywhere),
        (CellsKeys.PageDown, "PageDown", true, false, false, "worksheet.next", ShortcutScope.Everywhere),
        ('Z', "Z", true, false, false, "edit.undo", ShortcutScope.NotWhileTyping),
        ('Y', "Y", true, false, false, "edit.redo", ShortcutScope.NotWhileTyping),
        ('Z', "Z", true, true, false, "edit.redo", ShortcutScope.NotWhileTyping),
        ('X', "X", true, false, false, "edit.cut", ShortcutScope.NotWhileTyping),
        ('C', "C", true, false, false, "edit.copy", ShortcutScope.NotWhileTyping),
        ('V', "V", true, false, false, "edit.paste", ShortcutScope.NotWhileTyping),
        ('B', "B", true, false, false, "format.bold", ShortcutScope.Sheet),
        ('I', "I", true, false, false, "format.italic", ShortcutScope.Sheet),
        ('U', "U", true, false, false, "format.underline", ShortcutScope.Sheet),
        ('M', "M", true, false, false, "format.merge", ShortcutScope.Sheet),
        ('D', "D", true, false, false, "edit.fill-down", ShortcutScope.NotWhileTyping),
        ('R', "R", true, false, false, "edit.fill-right", ShortcutScope.NotWhileTyping),
        ('K', "K", true, false, false, "insert.hyperlink", ShortcutScope.Sheet),
        ('L', "L", true, true, false, "data.filter", ShortcutScope.Sheet),
        ('L', "L", true, false, true, "data.filter.reapply", ShortcutScope.Sheet),
        (CellsKeys.Right, "Right", false, true, true, "data.group", ShortcutScope.Sheet),
        (CellsKeys.Left, "Left", false, true, true, "data.ungroup", ShortcutScope.Sheet),
        (CellsKeys.F2, "F2", false, true, false, "edit.insert-note", ShortcutScope.Sheet),
    ];

    private bool HandleShortcut(UiInputEvent input)
    {
        if (!CellsKeys.IsPress(input))
            return false;

        // Some hosts put "Arrow" in front of the names of the arrow keys.
        string? key = input.KeyName?.StartsWith("Arrow", StringComparison.OrdinalIgnoreCase) == true ? input.KeyName[5..] : input.KeyName;
        foreach (var shortcut in Shortcuts)
        {
            if (shortcut.Control == CellsKeys.HasControl(input) && shortcut.Shift == CellsKeys.HasShift(input) && shortcut.Alt == CellsKeys.HasAlt(input)
                && (CellsKeys.Is(input, shortcut.Key, shortcut.Name) || string.Equals(key, shortcut.Name, StringComparison.OrdinalIgnoreCase)))
            {
                // A shortcut that does not apply here is still spent. It must not reach the sheet by another way.
                return !IsAvailable(shortcut.Scope) || _dispatcher.TryExecute(shortcut.Command);
            }
        }

        return false;
    }

    protected override bool OnInput(UiInputEvent input)
    {
        if (HandleShortcut(input))
            return true;
        if (!CellsKeys.IsPress(input) || CellsKeys.HasControl(input) || CellsKeys.HasAlt(input))
            return base.OnInput(input);
        if (CellsKeys.Is(input, CellsKeys.F6, "F6"))
        {
            MoveToNextArea(CellsKeys.HasShift(input) ? -1 : 1);
            return true;
        }

        if (CellsKeys.Is(input, CellsKeys.Escape, "Escape") && (EndRenameWithEscape() || CloseFrontPanel() || ReturnToSheet()))
            return true;
        if (Session?.FocusedElement == _sheetTabs && HandleTabStripKey(input))
            return true;
        return CellsKeys.HandleTab(input, this) || base.OnInput(input);
    }

    /// <summary>
    /// Gives a modal dialog of the toolkit, such as the file dialog, the Tab key that it does not handle itself. Hosts call
    /// this for input that nothing took, and for dialogs in a window of their own with the session of that window.
    /// </summary>
    public static bool MoveFocusInDialog(UiSession session, UiInputEvent input)
    {
        ArgumentNullException.ThrowIfNull(session);
        var dialog = session.ModalElement ?? session.Roots.OfType<Broiler.UI.Dialog.UiDialog>().FirstOrDefault();
        return dialog is not null && CellsKeys.HandleTab(input, dialog);
    }

    private bool EndRenameWithEscape()
    {
        if (!IsRenamingWorksheet)
            return false;
        EndRename();
        return true;
    }

    /// <summary>Brings the focus back from the bars around the sheet.</summary>
    private bool ReturnToSheet()
    {
        if (Session?.FocusedElement is null || _cellControl.Grid.ContainsFocus())
            return false;
        _cellControl.Grid.KeyboardTarget.Focus();
        return true;
    }

    private bool HandleTabStripKey(UiInputEvent input)
    {
        if (CellsKeys.Is(input, CellsKeys.F2, "F2"))
            RunCommand(BeginRenameWorksheet);
        else if (CellsKeys.Is(input, CellsKeys.Delete, "Delete"))
            RunCommand(AskToRemoveWorksheet);
        else if (CellsKeys.Is(input, CellsKeys.Apps, "Apps") || CellsKeys.Is(input, CellsKeys.Apps, "ContextMenu") || CellsKeys.Is(input, CellsKeys.Enter, "Enter"))
            OpenWorksheetMenu(_sheetTabs.GetTabHeaderBounds(_sheetTabs.SelectedIndex));
        else
            return false;
        return true;
    }

    private bool IsAvailable(ShortcutScope scope)
    {
        if (scope == ShortcutScope.Everywhere || Session?.FocusedElement is not { } focused)
            return true;
        if (Overlays.Any(o => o.Visibility == UiVisibility.Visible && o.ContainsFocus()))
            return false;
        bool inCell = _cellControl.ContainsFocus() || _cellEditLine.ContainsFocus();
        return focused is not StandardEdit || (inCell && scope == ShortcutScope.Sheet);
    }

    /// <summary>
    /// Moves the focus between the menu, the toolbar, the formula bar, the formats, the sheet, its tabs and an open panel.
    /// Tab stays in the sheet to move through cells, so this is the way out of it.
    /// </summary>
    private void MoveToNextArea(int step)
    {
        if (Session is null)
            return;

        // The control to start with comes first in each area. Which buttons fit may have changed with the window.
        UpdateToolbarStop();
        List<UiElement?[]> areas =
        [
            [_menu],
            [_toolbarStop, _toolbar],
            [_cellEditLine.EditBox],
            [_entryMode.Element, _applyValueButton, _calculateButton, _preset.Element, _numberFormat, _applyFormatButton],
            [_cellControl.Grid.KeyboardTarget, _cellControl],
            [IsRenamingWorksheet ? _sheetName : _sheetTabs, _previousSheet, _nextSheet, _addSheet, _renameSheet, _removeSheet, _sheetActions],
            [_readStatus],
        ];
        areas.AddRange(Overlays.Where(o => o.Visibility == UiVisibility.Visible).Select(o => new UiElement?[]
        {
            o switch { CellsPanel panel => panel.FirstField, Cells.UI.FindReplacePanel find => find.SearchEdit, _ => o }, o
        }));

        int current = areas.FindIndex(area => area.Any(part => part?.ContainsFocus() == true));
        if (current < 0)
            current = step > 0 ? -1 : 0;
        for (int i = 1; i <= areas.Count; i++)
        {
            var target = areas[((current + step * i) % areas.Count + areas.Count) % areas.Count][0];
            if (target is { CanFocus: true })
            {
                target.Focus();
                return;
            }
        }
    }

    /// <summary>
    /// Makes the toolbar one stop for Tab, at the button that was used last. The arrow keys move along the bar, so that Tab
    /// does not have to pass every button on it.
    /// </summary>
    private void UpdateToolbarStop()
    {
        var focused = Session?.FocusedElement as StandardButton;
        if (focused?.Parent == _toolbar)
            _toolbarStop = focused;
        if (_toolbarStop is not { CanFocus: true } || _toolbar.OverflowItems.Contains(_toolbarStop))
            _toolbarStop = focused?.Parent == _toolbar ? focused : _toolbar.Children.OfType<StandardButton>().FirstOrDefault(b => b.CanFocus);
        foreach (var child in _toolbar.Children)
            child.IsTabStop = child == _toolbarStop;
    }
}
