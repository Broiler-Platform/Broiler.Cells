using Broiler.Graphics.Geometry;
using Broiler.Graphics.Text;
using Broiler.UI;
using Broiler.UI.Button.Standard;
using Broiler.UI.Dialog;
using Broiler.UI.Dialog.Standard;
using Broiler.UI.Label;
using Broiler.UI.Label.Standard;
using Broiler.UI.ScrollView;
using Broiler.UI.ScrollView.Standard;
using Broiler.UI.Standard;
using Broiler.UI.Window;

namespace Broiler.Cells.UI;

/// <summary>Asks a question that has to be answered before work continues, in a modal dialog.</summary>
internal static class CellsPrompt
{
    private const double Width = 480;

    /// <summary>
    /// Shows the question. Exactly one of the answers runs, on the UI thread, after the dialog closed. Escape and the
    /// close button give the last answer, which is therefore always the harmless one. The answer that starts with the
    /// focus is the first one unless <paramref name="preferLast"/> says otherwise, for questions about losing work.
    /// </summary>
    public static StandardDialog Ask(UiWindow owner, BSize viewport, string title, string question,
        (string Text, Action Run)[] answers, bool preferLast = false)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentOutOfRangeException.ThrowIfZero(answers.Length);
        var dialog = new StandardDialog { Title = title, CanClose = !OperatingSystem.IsBrowser() };
        int chosen = answers.Length - 1;
        int preferred = preferLast ? answers.Length - 1 : 0;
        var buttons = answers.Select((answer, index) => PanelControls.Button(answer.Text, answer.Text, () =>
        {
            chosen = index;
            dialog.Accept();
        }, isPrimary: index == preferred)).ToArray();

        var content = new Content(question, buttons, () => dialog.Cancel());
        double width = Math.Min(Width, Math.Max(0, viewport.Width - 16));
        double height = Math.Min(content.GetNaturalHeight(width - dialog.Padding * 2) + dialog.TitleBarHeight + dialog.Padding * 2 + 4, Math.Max(0, viewport.Height - 16));
        dialog.PreferredSize = new BSize(width, height);
        dialog.AddChild(content);
        dialog.ResultCompleted += (_, _) =>
        {
            // A dialog in a native window of its own is still closing here. Its owner may be closed by the answer, so
            // let the dialog finish first.
            if (dialog.IsBrokenOut && owner.Session is { } session)
                session.Dispatcher.Post(answers[chosen].Run);
            else
                answers[chosen].Run();
        };
        _ = dialog.ShowModal(owner, new BRect((viewport.Width - width) / 2, (viewport.Height - height) / 2, width, height));
        buttons[preferred].Focus();
        content.Session?.AnnounceStatus(content, $"{title}. {question}");
        return dialog;
    }

    private sealed class Content : UiElement
    {
        private const double ButtonHeight = 30;
        private const double Gap = 8;
        private readonly StandardScrollView _scroll;
        private readonly StandardLabel _question;
        private readonly StandardButton[] _buttons;
        private readonly Action _cancel;

        public Content(string question, StandardButton[] buttons, Action cancel)
        {
            _buttons = buttons;
            _cancel = cancel;
            _question = new StandardLabel(question)
            {
                IsLiteral = true,
                Font = new BFontStyle("Segoe UI", 13),
                Foreground = CellsPalette.Title,
                Wrapping = UiTextWrapping.Wrap,
            };
            _scroll = new StandardScrollView
            {
                AccessibleName = "Question",
                Constraint = UiScrollConstraint.ConstrainWidth,
                ScrollbarThickness = 10,
                FocusWhenScrollable = true,
            };
            _scroll.AddChild(_question);
            AddChild(_scroll);
            foreach (var button in buttons)
                AddChild(button);
        }

        // Answers can be long, such as a file name. They go side by side when they fit, and below each other otherwise.
        private bool StacksButtons(double width) => _buttons.Sum(ButtonWidth) + Gap * (_buttons.Length - 1) > width;
        private static double ButtonWidth(StandardButton button) => Math.Max(84, BTextMeasurer.MeasureAdvance(button.Text, button.Font) + 24);
        private double ButtonArea(double width) => StacksButtons(width) ? _buttons.Length * (ButtonHeight + 6) - 6 : ButtonHeight;

        public double GetNaturalHeight(double width)
        {
            _question.Measure(new BSize(width, double.PositiveInfinity));
            return _question.DesiredSize.Height + 14 + ButtonArea(width);
        }

        protected override BSize MeasureCore(BSize availableSize)
        {
            _scroll.Measure(new BSize(availableSize.Width, Math.Max(0, availableSize.Height - ButtonArea(availableSize.Width) - 14)));
            foreach (var button in _buttons)
                button.Measure(new BSize(availableSize.Width, ButtonHeight));
            return availableSize;
        }

        protected override void ArrangeCore(BRect bounds)
        {
            double area = ButtonArea(bounds.Width);
            double top = bounds.Bottom - area;
            _scroll.Arrange(new BRect(bounds.Left, bounds.Top, bounds.Width, Math.Max(0, top - 14 - bounds.Top)));
            if (StacksButtons(bounds.Width))
            {
                for (int i = 0; i < _buttons.Length; i++)
                    _buttons[i].Arrange(new BRect(bounds.Left, top + i * (ButtonHeight + 6), bounds.Width, ButtonHeight));
                return;
            }

            double x = bounds.Right - _buttons.Sum(ButtonWidth) - Gap * (_buttons.Length - 1);
            foreach (var button in _buttons)
            {
                double width = ButtonWidth(button);
                button.Arrange(new BRect(x, top, width, ButtonHeight));
                x += width + Gap;
            }
        }

        protected override bool OnInput(UiInputEvent input)
        {
            if (CellsKeys.IsPress(input))
            {
                if (CellsKeys.Is(input, CellsKeys.Escape, "Escape"))
                {
                    _cancel();
                    return true;
                }

                if (CellsKeys.HandleTab(input, this))
                    return true;

                int step = CellsKeys.Is(input, CellsKeys.Right, "Right") || CellsKeys.Is(input, CellsKeys.Down, "Down") ? 1
                    : CellsKeys.Is(input, CellsKeys.Left, "Left") || CellsKeys.Is(input, CellsKeys.Up, "Up") ? -1 : 0;
                int focused = Array.FindIndex(_buttons, b => b == Session?.FocusedElement);
                if (step != 0 && focused >= 0)
                {
                    _buttons[(focused + step + _buttons.Length) % _buttons.Length].Focus();
                    return true;
                }
            }

            return base.OnInput(input);
        }

        protected override UiSemanticNode GetSemanticNodeCore() => base.GetSemanticNodeCore() with { Role = UiSemanticRole.Group };
    }
}
