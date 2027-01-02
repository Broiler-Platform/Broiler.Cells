using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Broiler.Cells.Windows;
using Broiler.Native.Windows;
using Xunit;
using CellsView = Broiler.Cells.UI.CellsView;

namespace Broiler.Cells.Tests;

/// <summary>
/// The real Windows program on a thread of its own. Keys go to the window that has the keyboard, the way Windows sends
/// them, so a window that does not take the keyboard fails a test as it would fail a user.
/// </summary>
internal sealed class NativeStage : IDisposable
{
    public const int CloseCommand = 0xF060, MinimizeCommand = 0xF020, RestoreCommand = 0xF120;
    private const uint KeyDown = 0x0100, KeyUp = 0x0101, AltIsDown = 0x0004, SystemCommand = 0x0112, Quit = 0x0012;
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);
    private static readonly BlockingCollection<Action> Work = StartThread();

    private readonly CellsWindow _window = new();
    private readonly uint _thread = GetCurrentThreadId();

    private NativeStage()
    {
    }

    /// <summary>Starts the program, runs the test and ends the program.</summary>
    public static Task Run(Action<NativeStage> test)
    {
        var result = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Work.Add(() =>
        {
            try
            {
                using (var stage = new NativeStage())
                {
                    stage._window.Show();
                    stage.Main = stage._window.NativeHandle;
                    stage.Settle();
                    test(stage);
                }

                result.SetResult();
            }
            catch (Exception error)
            {
                result.SetException(error);
            }
        });
        return result.Task.WaitAsync(TimeSpan.FromMinutes(1)); // A window that hangs must not hang the test run.
    }

    // Like in the program, one thread has all the windows and lives as long as the process.
    private static BlockingCollection<Action> StartThread()
    {
        var work = new BlockingCollection<Action>();
        var thread = new Thread(() =>
        {
            foreach (var action in work.GetConsumingEnumerable())
                action();
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return work;
    }

    /// <summary>The main window.</summary>
    public nint Main { get; private set; }

    public CellsView View => _window.View;

    /// <summary>Whether the program left its message loop.</summary>
    public bool HasEnded { get; private set; }

    /// <summary>Handles messages until none is left.</summary>
    public void Settle()
    {
        var time = Stopwatch.StartNew();
        while (PeekMessage(out var message, 0, 0, 0, 1))
        {
            HasEnded |= message.Id == Quit;
            TranslateMessage(ref message);
            DispatchMessage(ref message);
            Assert.True(time.Elapsed < Patience, "The program does not come to rest.");
        }
    }

    /// <summary>Handles messages until something happened that also depends on other threads.</summary>
    public void Until(Func<bool> happened, string what)
    {
        var time = Stopwatch.StartNew();
        while (!happened())
        {
            Assert.True(time.Elapsed < Patience, "This did not happen: " + what);
            Settle();
            Thread.Sleep(2);
        }
    }

    /// <summary>Presses keys such as <c>Ctrl+F</c> or <c>Alt+F4</c> one after the other.</summary>
    public void Press(params string[] gestures)
    {
        foreach (string gesture in gestures)
        {
            string[] parts = gesture.Split('+');
            Press(CellsStage.KeyCode(parts[^1]), parts.Contains("Ctrl"), parts.Contains("Shift"), parts.Contains("Alt"));
        }
    }

    public void Type(string text)
    {
        foreach (char character in text)
        {
            short key = VkKeyScan(character);
            Press(key & 0xFF, control: false, shift: (key & 0x100) != 0, alt: false);
        }
    }

    private void Press(int key, bool control, bool shift, bool alt)
    {
        Hold(true);
        Send(KeyDown, 0);
        Send(KeyUp, 0xC0000000); // Released, by the window that has the keyboard by then.
        Hold(false);

        void Hold(bool isDown)
        {
            byte[] keys = new byte[256];
            Assert.True(GetKeyboardState(keys));
            foreach (var (modifier, isUsed) in new[] { (0x11, control), (0x10, shift), (0x12, alt) })
                keys[modifier] = (byte)(isDown && isUsed ? 0x80 : 0);
            Assert.True(SetKeyboardState(keys));
        }

        void Send(uint message, uint state)
        {
            if (HasEnded)
                return;
            nint window = GetFocus();
            Assert.True(window != 0, "No window has the keyboard.");
            state |= 1 | (MapVirtualKey((uint)key, 0) << 16) | (alt ? 0x20000000u : 0);
            Assert.True(PostMessage(window, alt ? message + AltIsDown : message, key, (nint)(int)state));
            Settle();
        }
    }

    /// <summary>Presses a key and draws the main window at once, before any message that is waiting.</summary>
    public void PressAndDraw(string key)
    {
        SendMessage(GetFocus(), KeyDown, CellsStage.KeyCode(key), 1);
        RedrawWindow(Main, 0, 0, 0x181); // Everything in it is invalid and has to be drawn now.
    }

    /// <summary>Sends what a button in the title bar, the window menu or the taskbar sends.</summary>
    public void Command(nint window, int command)
    {
        Assert.True(PostMessage(window, SystemCommand, command, 0));
        Settle();
    }

    /// <summary>The visible windows of the program except the main window.</summary>
    public IReadOnlyList<nint> Dialogs
    {
        get
        {
            List<nint> windows = [];
            EnumThreadWindows(_thread, (window, _) =>
            {
                if (window != Main && IsWindowVisible(window))
                    windows.Add(window);
                return true;
            }, 0);
            return windows;
        }
    }

    /// <summary>The only open dialog, which has this title, has the keyboard and blocks the main window.</summary>
    public nint Dialog(string title)
    {
        nint dialog = Assert.Single(Dialogs);
        Assert.Equal(title, Title(dialog));
        Assert.True(HasKeyboard(dialog), $"The keyboard is not in {title}.");
        Assert.False(IsWindowEnabled(Main), $"The main window takes input behind {title}.");
        return dialog;
    }

    /// <summary>Whether the main window is there, alone, usable and ready for the keyboard.</summary>
    public bool IsBackInMain => !HasEnded && IsWindow(Main) && Dialogs.Count == 0 && IsWindowEnabled(Main) && !IsIconic(Main) && HasKeyboard(Main);

    /// <summary>Whether keys reach the surface inside the window. The window around it does not use them.</summary>
    public static bool HasKeyboard(nint window) => GetFocus() is var focus && focus != 0 && focus != window && GetAncestor(focus, 2) == window;

    public static (int X, int Y) Middle(nint window)
    {
        Assert.True(WindowNative.GetWindowRect(window, out var area));
        return ((area.Left + area.Right) / 2, (area.Top + area.Bottom) / 2);
    }

    public static string Title(nint window)
    {
        var title = new StringBuilder(200);
        _ = GetWindowText(window, title, title.Capacity);
        return title.ToString();
    }

    public void Dispose()
    {
        _window.Dispose();
        Settle();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Message
    {
        public nint Window;
        public uint Id;
        public nint First, Second;
        public uint Time;
        public int X, Y;
    }

    private delegate bool WindowCallback(nint window, nint state);

    [DllImport("user32", EntryPoint = "PeekMessageW")] private static extern bool PeekMessage(out Message message, nint window, uint first, uint last, uint remove);
    [DllImport("user32")] private static extern bool TranslateMessage(ref Message message);
    [DllImport("user32", EntryPoint = "DispatchMessageW")] private static extern nint DispatchMessage(ref Message message);
    [DllImport("user32", EntryPoint = "PostMessageW")] private static extern bool PostMessage(nint window, uint message, nint first, nint second);
    [DllImport("user32", EntryPoint = "SendMessageW")] public static extern nint SendMessage(nint window, uint message, nint first, nint second);
    [DllImport("user32")] private static extern bool GetKeyboardState(byte[] keys);
    [DllImport("user32")] private static extern bool SetKeyboardState(byte[] keys);
    [DllImport("user32", EntryPoint = "MapVirtualKeyW")] private static extern uint MapVirtualKey(uint key, uint kind);
    [DllImport("user32", EntryPoint = "VkKeyScanW")] private static extern short VkKeyScan(char character);
    [DllImport("user32")] private static extern nint GetFocus();
    [DllImport("user32")] private static extern bool RedrawWindow(nint window, nint area, nint region, uint flags);
    [DllImport("user32")] private static extern nint GetAncestor(nint window, uint which);
    [DllImport("user32")] private static extern bool EnumThreadWindows(uint thread, WindowCallback callback, nint state);
    [DllImport("user32")] private static extern bool IsWindowVisible(nint window);
    [DllImport("user32")] public static extern bool IsWindowEnabled(nint window);
    [DllImport("user32")] public static extern bool IsIconic(nint window);
    [DllImport("user32")] public static extern bool IsWindow(nint window);
    [DllImport("user32", EntryPoint = "GetWindowTextW", CharSet = CharSet.Unicode)] private static extern int GetWindowText(nint window, StringBuilder text, int length);
    [DllImport("kernel32")] private static extern uint GetCurrentThreadId();
}
