using System.ComponentModel;
using System.Runtime.InteropServices;

namespace ObsidianDiary.App;

internal sealed class GlobalHotkeyService : IDisposable
{
    private const int HotkeyId = 0x4F44;
    private const int ProbeHotkeyId = 0x4F45;
    private const int WmHotkey = 0x0312;
    private const int HwndMessage = -3;
    private const uint WmQuit = 0x0012;

    private readonly HotkeyGesture _gesture;
    private readonly Action _pressed;
    private readonly string _className =
        $"ObsidianJournalHotkey_{Environment.ProcessId}_{Guid.NewGuid():N}";
    private readonly ManualResetEventSlim _ready = new(false);
    private readonly WndProc _windowProcedure;
    private Thread? _thread;
    private uint _threadId;
    private IntPtr _window;
    private volatile bool _stopping;
    private string? _error;

    public GlobalHotkeyService(HotkeyGesture gesture, Action pressed)
    {
        _gesture = gesture;
        _pressed = pressed;
        _windowProcedure = WindowProcedure;
    }

    public string? Start()
    {
        _thread = new Thread(MessageLoop)
        {
            IsBackground = true,
            Name = "Obsidian Journal global hotkey"
        };
        _thread.Start();
        _ready.Wait(TimeSpan.FromSeconds(2));
        return _error;
    }

    public static string? CheckAvailability(HotkeyGesture gesture)
    {
        if (RegisterHotKey(
                IntPtr.Zero,
                ProbeHotkeyId,
                gesture.Modifiers,
                gesture.VirtualKey))
        {
            UnregisterHotKey(IntPtr.Zero, ProbeHotkeyId);
            return null;
        }

        var exception = new Win32Exception(Marshal.GetLastWin32Error());
        return exception.NativeErrorCode == 1409
            ? $"{gesture.Display} 已被其他程序占用"
            : exception.Message;
    }

    public void Dispose()
    {
        if (_thread is null)
        {
            return;
        }
        _stopping = true;
        if (_threadId != 0)
        {
            PostThreadMessage(_threadId, WmQuit, IntPtr.Zero, IntPtr.Zero);
        }
        _thread.Join(TimeSpan.FromSeconds(1));
        _ready.Dispose();
    }

    private void MessageLoop()
    {
        _threadId = GetCurrentThreadId();
        var instance = GetModuleHandle(null);
        var className = _className;
        var windowClass = new WindowClass
        {
            Size = (uint)Marshal.SizeOf<WindowClass>(),
            WindowProcedure = _windowProcedure,
            Instance = instance,
            ClassName = className
        };
        if (RegisterClassEx(ref windowClass) == 0)
        {
            SetError(new Win32Exception(Marshal.GetLastWin32Error()));
            return;
        }

        try
        {
            _window = CreateWindowEx(
                0,
                className,
                "Obsidian Journal",
                0,
                0,
                0,
                0,
                0,
                new IntPtr(HwndMessage),
                IntPtr.Zero,
                instance,
                IntPtr.Zero);
            if (_window == IntPtr.Zero)
            {
                SetError(new Win32Exception(Marshal.GetLastWin32Error()));
                return;
            }

            if (!RegisterHotKey(_window, HotkeyId, _gesture.Modifiers, _gesture.VirtualKey))
            {
                var exception = new Win32Exception(Marshal.GetLastWin32Error());
                SetError(new InvalidOperationException(
                    exception.NativeErrorCode == 1409
                        ? $"{_gesture.Display} 已被其他程序占用"
                        : exception.Message));
                return;
            }

            _ready.Set();
            while (!_stopping
                   && GetMessage(out var message, IntPtr.Zero, 0, 0) > 0)
            {
                TranslateMessage(ref message);
                DispatchMessage(ref message);
            }
        }
        finally
        {
            if (_window != IntPtr.Zero)
            {
                UnregisterHotKey(_window, HotkeyId);
                DestroyWindow(_window);
            }
            UnregisterClass(className, instance);
            _ready.Set();
        }
    }

    private IntPtr WindowProcedure(
        IntPtr window,
        uint message,
        IntPtr wParam,
        IntPtr lParam)
    {
        if (message == WmHotkey && wParam.ToInt32() == HotkeyId)
        {
            _pressed();
            return IntPtr.Zero;
        }
        return DefWindowProc(window, message, wParam, lParam);
    }

    private void SetError(Exception exception)
    {
        _error = exception.Message;
        _ready.Set();
    }

    private delegate IntPtr WndProc(
        IntPtr window,
        uint message,
        IntPtr wParam,
        IntPtr lParam);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WindowClass
    {
        public uint Size;
        public uint Style;
        public WndProc? WindowProcedure;
        public int ClassExtra;
        public int WindowExtra;
        public IntPtr Instance;
        public IntPtr Icon;
        public IntPtr Cursor;
        public IntPtr Background;
        public string? MenuName;
        public string? ClassName;
        public IntPtr SmallIcon;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Point
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Message
    {
        public IntPtr Window;
        public uint Id;
        public IntPtr WParam;
        public IntPtr LParam;
        public uint Time;
        public Point Position;
    }

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern ushort RegisterClassEx(ref WindowClass windowClass);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateWindowEx(
        uint extendedStyle,
        string className,
        string windowName,
        uint style,
        int x,
        int y,
        int width,
        int height,
        IntPtr parent,
        IntPtr menu,
        IntPtr instance,
        IntPtr parameter);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(
        IntPtr window,
        int id,
        uint modifiers,
        uint virtualKey);

    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr window, int id);

    [DllImport("user32.dll")]
    private static extern int GetMessage(
        out Message message,
        IntPtr window,
        uint messageFilterMin,
        uint messageFilterMax);

    [DllImport("user32.dll")]
    private static extern bool TranslateMessage(ref Message message);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr DispatchMessage(ref Message message);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr DefWindowProc(
        IntPtr window,
        uint message,
        IntPtr wParam,
        IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool DestroyWindow(IntPtr window);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool UnregisterClass(string className, IntPtr instance);

    [DllImport("user32.dll")]
    private static extern bool PostThreadMessage(
        uint threadId,
        uint message,
        IntPtr wParam,
        IntPtr lParam);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandle(string? moduleName);
}
