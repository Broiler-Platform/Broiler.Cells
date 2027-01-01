using Broiler.Cells.Core;
using Broiler.Documents.Model.Spreadsheets;
using Broiler.Graphics.Color;
using Broiler.Graphics.Geometry;
using Broiler.UI;

namespace Broiler.Cells.UI;

/// <summary>Explains why a value does not meet the data validation of its cell.</summary>
public sealed class ValidationAlertCard : MessagePanel
{
    public ValidationAlertCard() : base("Validation alert") => Closed += () => Dismissed?.Invoke();

    public bool IsCardVisible => IsPanelVisible;
    public ValidationResult? LastResult { get; private set; }
    public event Action? Dismissed;

    public void Show(ValidationResult result)
    {
        LastResult = result;
        Show(string.IsNullOrWhiteSpace(result.ErrorTitle) ? "Validation error" : result.ErrorTitle,
            string.IsNullOrWhiteSpace(result.ErrorMessage) ? "The value entered is not valid." : result.ErrorMessage);
    }

    public void Dismiss() => Hide();

    protected override void RenderCore(UiRenderContext context)
    {
        base.RenderCore(context);

        // A colored edge tells a refusal from a warning. The heading says it in words.
        var accent = LastResult?.ErrorStyle switch
        {
            DataValidationErrorStyle.Warning => new BColor(220, 140, 0),
            DataValidationErrorStyle.Information => new BColor(0, 120, 215),
            _ => new BColor(215, 40, 40)
        };
        context.RenderList.FillRect(new BRect(Bounds.X, Bounds.Y, 5, Bounds.Height), accent);
    }
}
