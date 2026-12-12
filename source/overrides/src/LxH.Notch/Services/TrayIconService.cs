using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;

namespace LxH.Notch.Services;

/// <summary>Native Windows notification-area icon with a lightweight WPF menu.</summary>
public sealed class TrayIconService : IDisposable
{
    private const uint NotifyAdd = 0x00000000;
    private const uint NotifyDelete = 0x00000002;
    private const uint NotifySetVersion = 0x00000004;
    private const uint NotifyMessage = 0x00000001;
    private const uint NotifyIcon = 0x00000002;
    private const uint NotifyTip = 0x00000004;
    private const uint IconVersion4 = 4;
    private const uint CallbackMessage = 0x8001;
    private const int WmLeftButtonUp = 0x0202;
    private const int WmLeftButtonDoubleClick = 0x0203;
    private const int WmRightButtonUp = 0x0205;
    private const int WmContextMenu = 0x007B;
    private const uint IdiApplication = 32512;

    private readonly Window _window;
    private readonly HwndSource _source;
    private readonly IntPtr _windowHandle;
    private NotifyIconData _data;
    private readonly ContextMenu _menu;
    private bool _disposed;

    public TrayIconService(Window window, Action show, Action hide, Action startFocus, Action exit)
    {
        _window = window;
        _windowHandle = new WindowInteropHelper(window).EnsureHandle();
        _source = HwndSource.FromHwnd(_windowHandle)
            ?? throw new InvalidOperationException("Could not attach the LxH Notch notification-area hook.");
        _source.AddHook(WindowMessageHook);

        _menu = new ContextMenu { Placement = PlacementMode.MousePoint };
        _menu.Items.Add(CreateItem("Show LxH Notch", show));
        _menu.Items.Add(CreateItem("Hide Notch", hide));
        _menu.Items.Add(new Separator());
        _menu.Items.Add(CreateItem("Start Focus Session", startFocus));
        _menu.Items.Add(new Separator());
        _menu.Items.Add(CreateItem("Exit LxH Notch", exit));

        _data = new NotifyIconData
        {
            Size = (uint)Marshal.SizeOf<NotifyIconData>(),
            WindowHandle = _windowHandle,
            Id = 1,
            Flags = NotifyMessage | NotifyIcon | NotifyTip,
            CallbackMessage = CallbackMessage,
            IconHandle = LoadIcon(IntPtr.Zero, new IntPtr(IdiApplication)),
            Tip = "LxH Notch"
        };

        if (!Shell_NotifyIcon(NotifyAdd, ref _data))
        {
            _source.RemoveHook(WindowMessageHook);
            throw new InvalidOperationException("Windows could not create the LxH Notch notification-area icon.");
        }

        _data.TimeoutOrVersion = IconVersion4;
        _ = Shell_NotifyIcon(NotifySetVersion, ref _data);
    }

    private static MenuItem CreateItem(string header, Action action)
    {
        var item = new MenuItem { Header = header };
        item.Click += (_, _) => action();
        return item;
    }

    private IntPtr WindowMessageHook(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (_disposed || message != CallbackMessage) return IntPtr.Zero;
        var callback = unchecked((int)(lParam.ToInt64() & 0xffff));
        if (callback is WmLeftButtonUp or WmLeftButtonDoubleClick)
        {
            _window.Show();
            _window.Activate();
            handled = true;
        }
        else if (callback is WmRightButtonUp or WmContextMenu)
        {
            _ = SetForegroundWindow(_windowHandle);
            _menu.PlacementTarget = _window;
            _menu.IsOpen = true;
            handled = true;
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _menu.IsOpen = false;
        _source.RemoveHook(WindowMessageHook);
        _ = Shell_NotifyIcon(NotifyDelete, ref _data);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NotifyIconData
    {
        public uint Size;
        public IntPtr WindowHandle;
        public uint Id;
        public uint Flags;
        public uint CallbackMessage;
        public IntPtr IconHandle;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string? Tip;
        public uint State;
        public uint StateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string? Info;
        public uint TimeoutOrVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string? InfoTitle;
        public uint InfoFlags;
        public Guid GuidItem;
        public IntPtr BalloonIcon;
    }

    [DllImport("shell32.dll", EntryPoint = "Shell_NotifyIconW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Shell_NotifyIcon(uint message, ref NotifyIconData data);

    [DllImport("user32.dll", EntryPoint = "LoadIconW", CharSet = CharSet.Unicode)]
    private static extern IntPtr LoadIcon(IntPtr instance, IntPtr iconName);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr window);
}