using Broiler.Graphics.Color;
using Broiler.Graphics.Geometry;
using Broiler.Graphics.Text;
using Broiler.UI;
using Broiler.UI.Button.Standard;
using Broiler.UI.CheckBox.Standard;
using Broiler.UI.ComboBox;
using Broiler.UI.ComboBox.Standard;
using Broiler.UI.Edit.Standard;
using Broiler.UI.Label;
using Broiler.UI.Label.Standard;

namespace Broiler.Cells.UI;

/// <summary>Creates the controls of the floating editors, so that they look and read alike.</summary>
internal static class PanelControls
{
    public static readonly BFontStyle Font = new("Segoe UI", 12);
    public static readonly BFontStyle StrongFont = new("Segoe UI", 12, BFontWeight.SemiBold);

    public static StandardLabel Label(string text) => new(text)
    {
        // Text comes from worksheets and files, so an ampersand is an ampersand.
        IsLiteral = true,
        Font = Font,
        Foreground = CellsPalette.Muted,
        Trimming = UiTextTrimming.CharacterEllipsis,
    };

    public static StandardEdit Edit(string name, string tip) => new()
    {
        AccessibleName = name,
        ToolTipText = tip,
        Font = Font,
        CornerRadius = 3,
        PaddingX = 6,
        PaddingY = 2,
        Background = CellsPalette.Surface,
        BorderColor = CellsPalette.WindowBorder,
        Foreground = CellsPalette.Title,
    };

    /// <summary>A button. Its accessible name says what it does when the caption alone is a symbol or ambiguous.</summary>
    public static StandardButton Button(string text, string tip, Action action, string? name = null, bool isPrimary = false)
    {
        var button = new StandardButton
        {
            Text = text,
            ToolTipText = tip,
            AccessibleName = name ?? text,
            CornerRadius = 3,
            Background = CellsPalette.ToolbarButton,
            BorderColor = CellsPalette.WindowBorder,
            Foreground = CellsPalette.Title,
            Font = Font,
            PaddingX = 8,
            PaddingY = 2,
            IsDefault = isPrimary,
        };
        button.Clicked += (_, _) => action();
        return button;
    }

    public static StandardCheckBox CheckBox(string text, string tip) => new()
    {
        Text = text,
        ToolTipText = tip,
        Font = Font,
        BoxSize = 14,
        Spacing = 6,
        PaddingX = 2,
        PaddingY = 4,
    };
}

/// <summary>
/// A drop-down list of named values. The current choice is always visible, and it is part of the accessible name because
/// the automation provider does not report a value for the toolkit's list.
/// </summary>
public sealed class ChoiceList<T>
{
    private readonly string _name;
    private readonly (T Value, string Text)[] _choices;
    private bool _isUpdating;

    public ChoiceList(string name, string tip, IEnumerable<(T Value, string Text)> choices)
    {
        _name = name;
        _choices = [.. choices];
        Element = new StandardComboBox
        {
            ToolTipText = tip,
            Font = PanelControls.Font,
            CornerRadius = 3,
            MaxDropDownItems = Math.Max(1, _choices.Length),
            ItemHeight = MaximumItemHeight,
            BorderColor = CellsPalette.WindowBorder,
        };
        Element.SetItems(_choices.Select((choice, index) => new UiComboBoxItem(index.ToString(System.Globalization.CultureInfo.InvariantCulture), choice.Text)));
        Element.SelectionChanged += (_, _) =>
        {
            UpdateName();
            if (!_isUpdating && Element.SelectedIndex >= 0)
                Chosen?.Invoke(_choices[Element.SelectedIndex].Value);
        };
        UpdateName();
    }

    private const double MaximumItemHeight = 22;
    private const double MinimumItemHeight = 15;

    public StandardComboBox Element { get; }

    /// <summary>Raised when the user picks a value, but not when the program sets one.</summary>
    public event Action<T>? Chosen;

    public IReadOnlyList<(T Value, string Text)> Choices => _choices;

    /// <summary>The text of the current choice, or an empty string when the value is none of the choices.</summary>
    public string SelectedText => Element.SelectedItem?.Text ?? string.Empty;

    public T? Value => Element.SelectedIndex >= 0 ? _choices[Element.SelectedIndex].Value : default;

    public void Show(T value)
    {
        _isUpdating = true;
        Element.SelectedIndex = Array.FindIndex(_choices, c => EqualityComparer<T>.Default.Equals(c.Value, value));
        _isUpdating = false;
        UpdateName();
    }

    /// <summary>
    /// Makes the rows low enough for the whole list to fit above or below the closed control. The toolkit's list does
    /// not scroll, so a row that does not fit could not be reached.
    /// </summary>
    public void Arrange(BRect bounds)
    {
        if (Element.Session is { } session && !bounds.IsEmpty)
        {
            double room = Math.Max(bounds.Top, session.Host.ViewportSize.Height - bounds.Bottom);
            Element.ItemHeight = Math.Clamp(Math.Floor(room / _choices.Length), MinimumItemHeight, MaximumItemHeight);
        }

        Element.Arrange(bounds);
    }

    private void UpdateName() => Element.AccessibleName = SelectedText.Length == 0 ? _name : $"{_name}: {SelectedText}";
}
