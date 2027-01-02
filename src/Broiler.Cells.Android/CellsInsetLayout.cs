using Android.Content;
using Android.OS;
using Android.Views;
using Android.Widget;

namespace Broiler.Cells.Android;

/// <summary>
/// Keeps its content clear of the system bars and of the on-screen keyboard. Older systems make the window smaller for the
/// keyboard. For a package that targets Android 15 or later, the keyboard covers the lower part of the window instead, and
/// with it the cell that is being edited or the buttons of a panel.
/// </summary>
internal sealed class CellsInsetLayout(Context context) : FrameLayout(context)
{
    public override WindowInsets? OnApplyWindowInsets(WindowInsets? insets)
    {
        if (insets is null)
            return null;

        if (Build.VERSION.SdkInt >= BuildVersionCodes.R)
        {
            var covered = insets.GetInsets(WindowInsets.Type.SystemBars() | WindowInsets.Type.DisplayCutout() | WindowInsets.Type.Ime());
            SetPadding(covered.Left, covered.Top, covered.Right, covered.Bottom);
        }
        else
        {
#pragma warning disable CS0618, CA1422
            SetPadding(insets.SystemWindowInsetLeft, insets.SystemWindowInsetTop, insets.SystemWindowInsetRight, insets.SystemWindowInsetBottom);
#pragma warning restore CS0618, CA1422
        }

        return insets;
    }
}
