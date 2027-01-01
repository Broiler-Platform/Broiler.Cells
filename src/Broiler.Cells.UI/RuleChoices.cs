using Broiler.Documents.Model.Spreadsheets;
using Broiler.Graphics.Color;

namespace Broiler.Cells.UI;

/// <summary>A conditional format rule that can be picked from the Format menu and in the panel.</summary>
public readonly record struct RuleChoice(ConditionalFormatRuleType Type, ConditionalFormatOperator Operator)
{
    /// <summary>How many values the rule compares with.</summary>
    public int ValueCount => Type switch
    {
        ConditionalFormatRuleType.CellIs => Operator is ConditionalFormatOperator.Between or ConditionalFormatOperator.NotBetween ? 2 : 1,
        ConditionalFormatRuleType.ContainsText => 1,
        _ => 0,
    };
}

/// <summary>
/// The choices for rules, in one place. The menu and the panels read the same table, so a rule that one of them offers
/// can always be seen and picked again in the other.
/// </summary>
public static class RuleChoices
{
    /// <summary>The rules with the command that opens the panel for each, and the wording of both.</summary>
    public static readonly IReadOnlyList<(RuleChoice Rule, string Command, string MenuText, string Text)> ConditionalFormats =
    [
        (new(ConditionalFormatRuleType.CellIs, ConditionalFormatOperator.GreaterThan), "greater-than", "Highlight Cells > Greater Than...", "Greater than"),
        (new(ConditionalFormatRuleType.CellIs, ConditionalFormatOperator.LessThan), "less-than", "Highlight Cells < Less Than...", "Less than"),
        (new(ConditionalFormatRuleType.CellIs, ConditionalFormatOperator.Between), "between", "Highlight Cells Between...", "Between"),
        (new(ConditionalFormatRuleType.CellIs, ConditionalFormatOperator.Equal), "equal-to", "Highlight Cells Equal To...", "Equal to"),
        (new(ConditionalFormatRuleType.ContainsText, ConditionalFormatOperator.None), "text-contains", "Highlight Text that Contains...", "Text contains"),
        (new(ConditionalFormatRuleType.DuplicateValues, ConditionalFormatOperator.None), "duplicate-values", "Highlight Duplicate Values...", "Duplicate values"),
        (new(ConditionalFormatRuleType.ColorScale, ConditionalFormatOperator.None), "color-scale", "Apply Color Scale...", "Color scale"),
    ];

    /// <summary>The name of a rule, including rules that come from files and that the panel does not offer.</summary>
    public static string Describe(ConditionalFormatRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        foreach (var choice in ConditionalFormats)
        {
            if (choice.Rule.Type == rule.Type && (rule.Type != ConditionalFormatRuleType.CellIs || choice.Rule.Operator == rule.Operator))
                return choice.Text;
        }

        // For example "NotContainsText" becomes "Not contains text".
        string name = rule.Type == ConditionalFormatRuleType.CellIs ? rule.Operator.ToString() : rule.Type.ToString();
        return string.Concat(name.Select((c, i) => i > 0 && char.IsUpper(c) ? " " + char.ToLowerInvariant(c) : c.ToString()));
    }

    public static readonly IReadOnlyList<(string Name, BColor Fill, BColor Text)> Styles =
    [
        ("Light red", new BColor(255, 199, 206), new BColor(156, 0, 6)),
        ("Light green", new BColor(198, 239, 206), new BColor(0, 97, 0)),
        ("Light yellow", new BColor(255, 235, 156), new BColor(156, 101, 0)),
    ];

    public static readonly IReadOnlyList<(DataValidationType Type, string Text)> ValidationTypes =
    [
        (DataValidationType.None, "Any value"),
        (DataValidationType.List, "List of items"),
        (DataValidationType.WholeNumber, "Whole number"),
        (DataValidationType.Decimal, "Decimal number"),
        (DataValidationType.Date, "Date"),
        (DataValidationType.TextLength, "Text length"),
        (DataValidationType.Custom, "Custom formula"),
    ];

    public static readonly IReadOnlyList<(DataValidationOperator Operator, string Text)> ValidationOperators =
    [
        (DataValidationOperator.Between, "Between"),
        (DataValidationOperator.NotBetween, "Not between"),
        (DataValidationOperator.Equal, "Equal to"),
        (DataValidationOperator.NotEqual, "Not equal to"),
        (DataValidationOperator.GreaterThan, "Greater than"),
        (DataValidationOperator.LessThan, "Less than"),
        (DataValidationOperator.GreaterThanOrEqual, "Greater than or equal to"),
        (DataValidationOperator.LessThanOrEqual, "Less than or equal to"),
    ];

    public static readonly IReadOnlyList<(DataValidationErrorStyle Style, string Text)> AlertStyles =
    [
        (DataValidationErrorStyle.Stop, "Stop: refuse the value"),
        (DataValidationErrorStyle.Warning, "Warning: accept it and warn"),
        (DataValidationErrorStyle.Information, "Information: accept it and tell"),
    ];
}
