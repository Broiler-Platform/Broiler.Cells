using Broiler.Cells.Core;
using Broiler.Documents.Model;
using Broiler.Documents.Model.Spreadsheets;
using Broiler.Graphics.Color;
using Broiler.Graphics.Geometry;
using Broiler.UI;
using Broiler.UI.Button.Standard;
using Broiler.UI.Edit.Standard;
using Broiler.UI.Label.Standard;

namespace Broiler.Cells.UI;

/// <summary>Creates and clears the conditional formatting of one range.</summary>
public sealed class ConditionalFormatPanel : CellsPanel
{
    public const double PanelWidth = 380;

    private static readonly ColorScaleConfiguration Scale = new(
        MinColor: new BColor(248, 105, 107), MaxColor: new BColor(99, 190, 123), MidColor: new BColor(255, 235, 132));

    private readonly ChoiceList<RuleChoice> _rule = new("Rule", "Which cells are highlighted", RuleChoices.ConditionalFormats.Select(c => (c.Rule, c.Text)));
    private readonly ChoiceList<int> _style = new("Style", "How matching cells look", RuleChoices.Styles.Select((s, i) => (i, s.Name)));
    private readonly PanelRow _firstRow, _secondRow, _styleRow;
    private readonly StandardLabel _summary;
    private readonly StyleSwatch _swatch = new();
    private CellRangeAddress? _rescopingConfirmed;
    private SheetModel? _defaultSheet;

    public ConditionalFormatPanel() : base("Conditional Formatting", PanelWidth)
    {
        RangeEdit = PanelControls.Edit("Format range", "Cells to format, such as A1:B10");
        Val1Edit = PanelControls.Edit("Value", "Value to compare with");
        Val2Edit = PanelControls.Edit("Second value", "Upper limit");
        ApplyButton = PanelControls.Button("Apply", "Add the rule (Enter)", Apply, "Apply rule", isPrimary: true);
        ClearButton = PanelControls.Button("Clear", "Remove rules from the range", Clear, "Clear rules from the range");
        _summary = PanelControls.Label(string.Empty);

        Rows.Add("Range", new PanelItem(RangeEdit));
        Rows.Add("Rule", new PanelItem(_rule.Element, Arrange: _rule.Arrange));
        _firstRow = Rows.Add("Value", new PanelItem(Val1Edit));
        _secondRow = Rows.Add("and", new PanelItem(Val2Edit));
        _styleRow = Rows.Add("Style", new PanelItem(_style.Element, Arrange: _style.Arrange));
        Rows.Add("Preview", new PanelItem(_swatch, 48), new PanelItem(_summary));
        AddAction(ApplyButton, 90);
        AddAction(ClearButton, 110);
        AddAction(PanelControls.Button("Close", "Close without changes (Esc)", Hide), 90, atEnd: true);

        _rule.Chosen += _ => ShowFields();
        _style.Chosen += _ => UpdatePreview();
        foreach (var edit in new[] { RangeEdit, Val1Edit, Val2Edit })
        {
            edit.Submitted += (_, _) => Apply();
            edit.TextChanged += (_, _) => UpdatePreview();
        }

        RangeEdit.TextChanged += (_, _) =>
        {
            _rescopingConfirmed = null;
            ClearButton.Text = "Clear";
        };
        _rule.Show(RuleChoices.ConditionalFormats[0].Rule);
        _style.Show(0);
        ShowFields();
    }

    public event EventHandler? RuleApplied;
    public event EventHandler? RulesCleared;
    public event EventHandler? CloseRequested;

    public CellRangeAddress CurrentRange { get; private set; }
    public ConditionalFormatRuleType SelectedType => _rule.Value.Type;
    public ConditionalFormatOperator SelectedOperator => _rule.Value.Operator;

    /// <summary>The name of the chosen rule, as shown in the list.</summary>
    public string SelectedRuleText => _rule.SelectedText;

    /// <summary>The range, condition and style in one sentence.</summary>
    public string PreviewText => _summary.Text;

    public StandardEdit RangeEdit { get; }
    public StandardEdit Val1Edit { get; }
    public StandardEdit Val2Edit { get; }
    public StandardButton ApplyButton { get; }
    public StandardButton ClearButton { get; }

    private protected override UiElement InitialFocus => Val1Edit.Visibility == UiVisibility.Visible ? Val1Edit : _rule.Element;

    /// <summary>Chooses the sheet for a later <see cref="ShowForRange"/> without one.</summary>
    public void SetSheet(SheetModel sheet) => _defaultSheet = sheet;

    public void ShowForRange(
        CellRangeAddress range,
        SheetModel? sheet = null,
        ConditionalFormatRuleType ruleType = ConditionalFormatRuleType.CellIs,
        ConditionalFormatOperator op = ConditionalFormatOperator.GreaterThan)
    {
        CurrentRange = range;
        RangeEdit.Text = CellRanges.Describe(range);
        Val1Edit.Text = string.Empty;
        Val2Edit.Text = string.Empty;
        _rescopingConfirmed = null;
        ClearButton.Text = "Clear";
        SelectRule(ruleType, op);
        Open(sheet ?? _defaultSheet);
    }

    public void SelectRule(ConditionalFormatRuleType ruleType, ConditionalFormatOperator op)
    {
        _rule.Show(new RuleChoice(ruleType, ruleType == ConditionalFormatRuleType.CellIs ? op : ConditionalFormatOperator.None));
        ShowFields();
    }

    /// <summary>Chooses one of <see cref="RuleChoices.Styles"/>.</summary>
    public void SelectStylePreset(int preset)
    {
        _style.Show(preset);
        UpdatePreview();
    }

    private void ShowFields()
    {
        int values = _rule.Value.ValueCount;
        bool isText = SelectedType == ConditionalFormatRuleType.ContainsText;
        _firstRow.Label!.Text = isText ? "Text" : values == 2 ? "From" : "Value";
        Val1Edit.AccessibleName = isText ? "Text to find" : values == 2 ? "Lower limit" : "Value";
        _secondRow.Label!.Text = "To";
        Val2Edit.AccessibleName = "Upper limit";
        _firstRow.Show(values > 0);
        _secondRow.Show(values > 1);
        _styleRow.Show(SelectedType != ConditionalFormatRuleType.ColorScale);
        ClearError();
        UpdatePreview();
        Invalidate(UiInvalidationKind.Measure | UiInvalidationKind.Arrange | UiInvalidationKind.Render);
    }

    private void UpdatePreview()
    {
        string first = Val1Edit.Text.Trim(), second = Val2Edit.Text.Trim();
        string condition = _rule.Value.ValueCount switch
        {
            0 => SelectedRuleText.ToLowerInvariant(),
            1 => $"{SelectedRuleText.ToLowerInvariant()} {(first.Length == 0 ? "…" : first)}",
            _ => $"between {(first.Length == 0 ? "…" : first)} and {(second.Length == 0 ? "…" : second)}",
        };
        bool isScale = SelectedType == ConditionalFormatRuleType.ColorScale;
        _summary.Text = $"{RangeEdit.Text.Trim()}: {condition}";
        _summary.ToolTipText = isScale ? _summary.Text : $"{_summary.Text}, {_style.SelectedText.ToLowerInvariant()}";
        _summary.AccessibleName = "Preview: " + _summary.ToolTipText;
        _swatch.Show(isScale ? null : RuleChoices.Styles[Math.Max(0, _style.Value)]);
    }

    private protected override object CaptureState() => (RangeEdit.Text, _rule.Value, _style.Value, Val1Edit.Text, Val2Edit.Text);
    private protected override void Submit() => Apply();
    private protected override void OnClosed() => CloseRequested?.Invoke(this, EventArgs.Empty);

    public void Apply()
    {
        if (!CheckTarget() || !TryReadRange(RangeEdit, out var range))
            return;

        int values = _rule.Value.ValueCount;
        string first = Val1Edit.Text.Trim(), second = Val2Edit.Text.Trim();
        if (values > 0 && first.Length == 0)
        {
            ShowError(SelectedType == ConditionalFormatRuleType.ContainsText ? "Enter the text to look for." : "Enter a value to compare with.", Val1Edit);
            return;
        }

        if (values > 1 && second.Length == 0)
        {
            ShowError("Enter the upper limit too.", Val2Edit);
            return;
        }

        // Only "equal to" compares text as well.
        if (SelectedType == ConditionalFormatRuleType.CellIs && SelectedOperator != ConditionalFormatOperator.Equal)
        {
            var wrong = !IsNumber(first) ? Val1Edit : values > 1 && !IsNumber(second) ? Val2Edit : null;
            if (wrong is not null)
            {
                ShowError("Enter a number such as 10 or 2.5.", wrong);
                return;
            }
        }

        var style = RuleChoices.Styles[Math.Max(0, _style.Value)];
        bool isScale = SelectedType == ConditionalFormatRuleType.ColorScale;
        var format = new ConditionalFormat([range], [new ConditionalFormatRule(
            Type: SelectedType,
            Operator: SelectedOperator,
            Formula1: values > 0 ? first : null,
            Formula2: values > 1 ? second : null,
            Style: isScale ? null : new ConditionalFormatStyle(Shading: style.Fill, Foreground: style.Text),
            ColorScale: isScale ? Scale : null)]);

        // The same rule twice would look the same and have to be cleared twice.
        bool isPresent = TargetSheet!.ConditionalFormats.Any(f => f.Rules.SequenceEqual(format.Rules) && CellRanges.Covers(f.Ranges, range));
        if (!isPresent)
            Change("Conditional formatting", () => TargetSheet.AddConditionalFormat(format));
        CurrentRange = range;
        RuleApplied?.Invoke(this, EventArgs.Empty);
        Hide();
    }

    private static bool IsNumber(string text) =>
        double.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out _);

    public void Clear()
    {
        if (!CheckTarget() || !TryReadRange(RangeEdit, out var range))
            return;

        // Duplicates and color scales compare cells with each other. Taking some away can change how the others look,
        // which is not what "clear this range" says, so it is explained and has to be chosen once more.
        var rescoped = TargetSheet!.GetFormatsRescopedByClearing(range);
        if (rescoped.Count > 0 && _rescopingConfirmed != range)
        {
            _rescopingConfirmed = range;
            string left = CellRanges.Describe(rescoped.SelectMany(f => CellRanges.Subtract(f.Ranges, range)));
            string names = string.Join(" and ", rescoped.SelectMany(f => f.Rules).Where(ConditionalFormatEngine.DependsOnRange)
                .Select(r => RuleChoices.Describe(r).ToLowerInvariant()).Distinct());
            ShowError($"The rule for {names} compares all its cells with each other. Without {CellRanges.Describe(range)} it will only compare {left}, "
                + "and those cells can look different. Choose Clear anyway to go on.", RangeEdit);
            ClearButton.Text = "Clear anyway";
            FocusField(ClearButton);
            return;
        }

        Change("Clear conditional formatting", () => TargetSheet.ClearConditionalFormats(range));
        CurrentRange = range;
        RulesCleared?.Invoke(this, EventArgs.Empty);
        Hide();
    }

    /// <summary>Shows how a matching cell will look.</summary>
    private sealed class StyleSwatch : UiElement
    {
        private (string Name, BColor Fill, BColor Text)? _style;

        public void Show((string Name, BColor Fill, BColor Text)? style)
        {
            _style = style;
            AccessibleName = "Example of " + (style?.Name.ToLowerInvariant() ?? "the color scale");
            InvalidateRender();
        }

        protected override BSize MeasureCore(BSize availableSize) => new(availableSize.Width, PanelRows.LineHeight);

        protected override void RenderCore(UiRenderContext context)
        {
            var list = context.RenderList;
            var box = new BRect(Bounds.X, Bounds.Y + 3, Bounds.Width, Bounds.Height - 6);
            if (_style is { } style)
            {
                list.FillRect(box, style.Fill);
                list.DrawText(new Graphics.Text.BTextRun("123", PanelControls.Font, style.Text), new BPoint(box.X + 12, box.Y + 2));
            }
            else
            {
                for (int i = 0; i < 8; i++)
                {
                    double t = i / 7.0;
                    var color = t < 0.5
                        ? ConditionalFormatEngine.InterpolateColor(Scale.MinColor, Scale.MidColor!.Value, t * 2)
                        : ConditionalFormatEngine.InterpolateColor(Scale.MidColor!.Value, Scale.MaxColor, t * 2 - 1);
                    list.FillRect(new BRect(box.X + box.Width / 8 * i, box.Y, box.Width / 8 + 1, box.Height), color);
                }
            }

            list.StrokeRect(box, CellsPalette.WindowBorder, 1);
        }
    }
}
