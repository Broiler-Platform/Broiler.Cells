using Broiler.UI;
using Broiler.UI.ComboBox.Standard;
using Broiler.UI.Menu;

namespace Broiler.Cells.UI;

/// <summary>
/// Says which entry of a menu or an open list is highlighted. To a screen reader, the whole menu or list is one control that
/// has the focus, so it would stay silent while the arrow keys move through the entries.
/// </summary>
internal sealed class HighlightSpeech
{
    private string _last = string.Empty;

    /// <summary>Handles <see cref="UiSession.InputDispatched"/>.</summary>
    public void OnInputDispatched(object? sender, UiInputEvent input)
    {
        if (sender is not UiSession { IsDisposed: false } session)
            return;

        string entry = session.FocusedElement switch
        {
            UiMenu menu => Describe(menu),
            StandardComboBox { IsDropDownOpen: true } list when list.HighlightedIndex >= 0 && list.HighlightedIndex < list.Items.Count
                => list.Items[list.HighlightedIndex].Text,
            _ => string.Empty,
        };
        if (entry == _last)
            return;

        _last = entry;
        if (entry.Length > 0)
            session.AnnounceStatus(session.FocusedElement!, entry);
    }

    private static string Describe(UiMenu menu)
    {
        int[] path = menu.SelectedPath.Count > 0 ? [.. menu.SelectedPath] : [0];
        if (menu.GetItem(path) is not { } item)
            return string.Empty;

        string text = item.Text.TrimEnd(' ', '>');
        if (path.Length == 1 && menu.PresentationMode == UiMenuPresentationMode.MenuBar)
            return text + " menu";
        if (item.Children.Count > 0)
            text += ", submenu";
        if (item.IsCheckable)
            text += item.IsChecked ? ", on" : ", off";
        return string.IsNullOrEmpty(item.Accelerator) ? text : $"{text}, {item.Accelerator}";
    }
}
