# Adds messages to the Android head before it is built for the check: when the surface changes and when a frame is drawn.
import re
def change(path, pairs):
    text = open(path, encoding="utf-8").read()
    for old, new in pairs:
        assert text.count(old) == 1, old
        text = text.replace(old, new)
    open(path, "w", encoding="utf-8").write(text)

log = 'global::Android.Util.Log.Info("CellsTrace", '
change("src/Broiler.Cells.Android/MainActivity.cs", [
    ("        _view.RenderFrame = _app.RenderFrame;\n", f"""        _view.RenderFrame = () => {{ var list = _app.RenderFrame(); {log}$"frame {{_view.ViewportSize.Width:0}}x{{_view.ViewportSize.Height:0}}, layout {{_app.View.Bounds.Width:0}}x{{_app.View.Bounds.Height:0}}"); return list; }};
        _view.Holder!.AddCallback(new Trace());
        _view.LayoutChange += (_, e) => {log}$"view {{e.Right - e.Left}}x{{e.Bottom - e.Top}}");
"""),
    ("            _view.InvalidateFrame,\n", f"            () => {{ {log}\"invalidated\"); _view.InvalidateFrame(); }},\n"),
    ("    private sealed class BackCallback(", f"""    private sealed class Trace : Java.Lang.Object, ISurfaceHolderCallback
    {{
        public void SurfaceCreated(ISurfaceHolder holder) => {log}"surface created");
        public void SurfaceDestroyed(ISurfaceHolder holder) => {log}"surface destroyed");
        public void SurfaceChanged(ISurfaceHolder holder, global::Android.Graphics.Format format, int width, int height) => {log}$"surface {{width}}x{{height}}");
    }}

    private sealed class BackCallback("""),
])
change("src/Broiler.Cells.Android/CellsInsetLayout.cs", [
    ("            SetPadding(covered.Left, covered.Top, covered.Right, covered.Bottom);\n", f"            SetPadding(covered.Left, covered.Top, covered.Right, covered.Bottom);\n            {log}$\"covered {{covered.Left}},{{covered.Top}},{{covered.Right}},{{covered.Bottom}}\");\n"),
])
methods = [("SetComposingRegion(int start, int end)", "mark {start}-{end}"), ("SetComposingText(ICharSequence? text, int newCursorPosition)", "compose '{text}' {newCursorPosition}"),
    ("CommitText(ICharSequence? text, int newCursorPosition)", "commit '{text}' {newCursorPosition}"), ("FinishComposingText()", "finish"),
    ("DeleteSurroundingText(int beforeLength, int afterLength)", "delete {beforeLength},{afterLength}")]
change("src/Broiler.Cells.Android/CellsKeyboardView.cs",
    [(f"        public override bool {name}\n        {{\n", f"        public override bool {name}\n        {{\n            {log}$\"keyboard: {text}\");\n") for name, text in methods]
    + [("            keyboard.UpdateSelection(", f"            {log}$\"keyboard is told {{now}}\");\n            keyboard.UpdateSelection(")])
