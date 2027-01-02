using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace Broiler.Cells.Tests;

/// <summary>
/// What a screen reader gets from the program: a client of Windows UI Automation that asks for the focus and listens to
/// announcements. It works on other threads while the stage goes on handling messages, because the answers come from there.
/// </summary>
internal sealed class ScreenReader : IDisposable
{
    private const int ValueProperty = 30045, Subtree = 7;

    private readonly NativeStage _stage;
    private readonly Listener _listener = new();
    private readonly nint _automation;

    public ScreenReader(NativeStage stage)
    {
        _stage = stage;
        _automation = Ask(() =>
        {
            object client = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("e22ad333-b25f-460c-83d0-0581107395c9"), throwOnError: true)!)!;
            nint unknown = Marshal.GetIUnknownForObject(client);
            Marshal.ThrowExceptionForHR(Marshal.QueryInterface(unknown, new Guid("25f700c8-d816-4057-a9dc-3cbdee77e256"), out nint automation));
            Marshal.Release(unknown);

            Marshal.ThrowExceptionForHR(Method<AddFocusListener>(automation, 39)(automation, 0, _listener));
            Marshal.ThrowExceptionForHR(Method<GetElement>(automation, 5)(automation, out nint desktop));
            Marshal.ThrowExceptionForHR(Method<AddNotificationListener>(automation, 68)(automation, desktop, Subtree, 0, _listener));
            Marshal.Release(desktop);
            return automation;
        });
    }

    /// <summary>The name and the value of the control that has the keyboard, for the whole system.</summary>
    public (string Name, string Value) Focus => Ask(() =>
    {
        Marshal.ThrowExceptionForHR(Method<GetElement>(_automation, 8)(_automation, out nint element));
        try
        {
            return (Name(element), Value(element));
        }
        finally
        {
            Marshal.Release(element);
        }
    });

    /// <summary>Waits until something with this text is announced.</summary>
    public void WaitFor(string text) => _stage.Until(() => _listener.Announced.Any(a => a.Contains(text, StringComparison.Ordinal)),
        $"the announcement '{text}'. Announced: {string.Join(" | ", _listener.Announced)}");

    /// <summary>Waits until the focus is reported on a control with this name.</summary>
    public void WaitForFocus(string name) => _stage.Until(() => _listener.Focused.Contains(name),
        $"the focus on '{name}'. Focused: {string.Join(" | ", _listener.Focused)}");

    public void Forget()
    {
        _listener.Announced.Clear();
        _listener.Focused.Clear();
    }

    public void Dispose() => Ask(() =>
    {
        Marshal.ThrowExceptionForHR(Method<Call>(_automation, 41)(_automation));
        return Marshal.Release(_automation);
    });

    private T Ask<T>(Func<T> question)
    {
        var answer = Task.Run(question);
        _stage.Until(() => answer.IsCompleted, "an answer of UI Automation");
        return answer.GetAwaiter().GetResult();
    }

    private static string Name(nint element)
    {
        Marshal.ThrowExceptionForHR(Method<GetText>(element, 23)(element, out string? name));
        return name ?? string.Empty;
    }

    private static string Value(nint element)
    {
        Marshal.ThrowExceptionForHR(Method<GetProperty>(element, 10)(element, ValueProperty, out object? value));
        return value as string ?? string.Empty;
    }

    // The interfaces have up to 70 methods, and this needs seven of them. So they are called by their position.
    private static T Method<T>(nint target, int position) where T : Delegate =>
        Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(target), position * nint.Size));

    private delegate int Call(nint target);
    private delegate int GetElement(nint target, out nint element);
    private delegate int GetText(nint target, [MarshalAs(UnmanagedType.BStr)] out string? text);
    private delegate int GetProperty(nint target, int property, [MarshalAs(UnmanagedType.Struct)] out object? value);
    private delegate int AddFocusListener(nint target, nint cache, [MarshalAs(UnmanagedType.Interface)] IFocusListener listener);
    private delegate int AddNotificationListener(nint target, nint element, int scope, nint cache, [MarshalAs(UnmanagedType.Interface)] INotificationListener listener);

    private sealed class Listener : IFocusListener, INotificationListener
    {
        public ConcurrentQueue<string> Focused { get; } = new();
        public ConcurrentQueue<string> Announced { get; } = new();

        public int FocusChanged(nint element)
        {
            try
            {
                Focused.Enqueue(Name(element));
            }
            catch (COMException)
            {
                // The element is gone already. Its successor is reported as well.
            }

            return 0;
        }

        public int Notified(nint element, int kind, int processing, string? text, string? activity)
        {
            Announced.Enqueue(text ?? string.Empty);
            return 0;
        }
    }

    [ComImport, Guid("c270f6b5-5c69-4290-9745-7a7f97169468"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IFocusListener
    {
        [PreserveSig] int FocusChanged(nint element);
    }

    [ComImport, Guid("c7cb2637-e6c2-4d0c-85de-4948c02175c7"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface INotificationListener
    {
        [PreserveSig] int Notified(nint element, int kind, int processing, [MarshalAs(UnmanagedType.BStr)] string? text, [MarshalAs(UnmanagedType.BStr)] string? activity);
    }
}
