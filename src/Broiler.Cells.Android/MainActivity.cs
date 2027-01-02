using System;
using System.IO;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Graphics;
using Android.OS;
using Android.Views;
using Android.Widget;
using Android.Window;
using Broiler.Cells.Core;
using Broiler.Cells.UI;
using Broiler.Hosting.Android;

namespace Broiler.Cells.Android;

[Activity(
    Label = "Broiler Cells",
    Theme = "@android:style/Theme.Material.Light.NoActionBar",
    MainLauncher = true,
    Exported = true,
    // Android starts the activity again for a change that is not listed here, and the open workbook would be gone.
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize |
        ConfigChanges.SmallestScreenSize | ConfigChanges.ScreenLayout | ConfigChanges.UiMode |
        ConfigChanges.Density | ConfigChanges.FontScale | ConfigChanges.Locale | ConfigChanges.LayoutDirection |
        ConfigChanges.Keyboard | ConfigChanges.KeyboardHidden | ConfigChanges.Navigation,
    WindowSoftInputMode = SoftInput.AdjustResize)]
public sealed class MainActivity : Activity
{
    private const int OpenDocumentRequest = 1001;
    private const int CreateDocumentRequest = 1002;
    private AndroidBroilerView? _view;
    private CellsKeyboardView? _keyboard;
    private CellsUiHost? _host;
    private CellsApp? _app;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        Window?.SetSoftInputMode(SoftInput.AdjustResize);

        Broiler.Graphics.Text.BSystemFonts.InstallFontFileResolver();
        Broiler.Graphics.Imaging.BImageCodecs.Use(new Broiler.Media.MediaCodecCatalog(
            Broiler.Media.Image.Managed.ManagedImageCodecs.CreateCodecs()));

        _view = new AndroidBroilerView(this, CellsPalette.Canvas);
        _keyboard = new CellsKeyboardView(this, _view, text => _app?.Type(text));
        _host = new CellsUiHost(
            () => _view.ViewportSize,
            () => _view.Scale,
            _view.InvalidateFrame,
            _view.Present,
            _view.GetClipboardText,
            _view.SetClipboardText,
            _keyboard.NotifyCaretChanged,
            getRenderer: () => _view.Renderer);

        _app = new CellsApp(
            _host,
            Finish,
            compactMode: true,
            openUrl: url => StartActivity(new global::Android.Content.Intent(
                global::Android.Content.Intent.ActionView,
                global::Android.Net.Uri.Parse(url.AbsoluteUri))));

        _view.Holder?.AddCallback(new ResizeCallback(_view));
        _view.RenderFrame = _app.RenderFrame;
        _view.DispatchInput = input => _app.Dispatch(input);
        _view.GetSession = () => _app.Session;

        var content = new CellsInsetLayout(this);
        foreach (var view in new View[] { _keyboard, _view })
            content.AddView(view, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
        SetContentView(content);

        // Android 16 no longer calls OnBackPressed. Earlier systems do, and ignore this.
        if (Build.VERSION.SdkInt >= BuildVersionCodes.Tiramisu)
            OnBackInvokedDispatcher.RegisterOnBackInvokedCallback(IOnBackInvokedDispatcher.PriorityDefault, new BackCallback(GoBack));
    }

    protected override void OnResume()
    {
        base.OnResume();
        _view?.SetResumed(true);
    }

    protected override void OnPause()
    {
        _view?.SetResumed(false);
        base.OnPause();
    }

    protected override void OnDestroy()
    {
        _keyboard?.Close();
        _view?.Dispose();
        _app?.Dispose();
        _host?.Dispose();
        _app = null;
        _host = null;
        _view = null;
        _keyboard = null;
        base.OnDestroy();
    }

    public override bool DispatchKeyEvent(KeyEvent? e)
    {
        if (e is not null && _view?.ProcessKeyEvent(e) == true)
            return true;
        return base.DispatchKeyEvent(e);
    }

    public override void OnBackPressed() => GoBack();

    // Back closes a dialog or panel first, and asks about unsaved work before it ends the activity.
    private void GoBack()
    {
        if (_app is null)
            Finish();
        else
            _app.GoBack();
    }

    /// <summary>
    /// Draws again after the size changed. The system throws the first frame away if its buffer was prepared for the old
    /// size, and the old picture would stay on the screen until the next touch.
    /// </summary>
    private sealed class ResizeCallback(AndroidBroilerView view) : Java.Lang.Object, ISurfaceHolderCallback
    {
        public void SurfaceChanged(ISurfaceHolder holder, Format format, int width, int height)
        {
            foreach (int delay in new[] { 50, 300 })
                view.PostDelayed(view.InvalidateFrame, delay);
        }

        public void SurfaceCreated(ISurfaceHolder holder)
        {
        }

        public void SurfaceDestroyed(ISurfaceHolder holder)
        {
        }
    }

    private sealed class BackCallback(Action goBack) : Java.Lang.Object, IOnBackInvokedCallback
    {
        public void OnBackInvoked() => goBack();
    }
}
