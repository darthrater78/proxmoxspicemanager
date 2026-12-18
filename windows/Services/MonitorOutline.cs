using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace ProxmoxSpiceManager.Services;

// A frame in the accent colour around one monitor for two seconds, with its number in the middle,
// like the border around a shared screen: shows which screen "Monitor N" is when it is picked and
// when a console opens there. Click-through, never takes focus. Same as the Linux app.
public static class MonitorOutline
{
    static Window? _current;

    public static void Show(int number, IReadOnlyList<MonitorInfo> monitors)
    {
        if (number < 1 || number > monitors.Count)
            return;
        Close();
        // The monitor's rectangle in this process's own coordinates (what SetWindowPos takes),
        // found by device name, so display scaling can't move the frame
        if (Bounds(monitors[number - 1].Device) is not RECT r)
            return;

        var win = Build(number);
        var hwnd = new WindowInteropHelper(win).EnsureHandle();
        SetWindowLong(hwnd, ExStyle, GetWindowLong(hwnd, ExStyle) | Transparent | ToolWindow | NoActivate);
        // Placed before it is shown, so it never appears anywhere else; again after, in case Show moved it
        SetWindowPos(hwnd, TopMost, r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top, NoActivateFlag);
        win.Show();
        SetWindowPos(hwnd, TopMost, r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top, NoActivateFlag);
        _current = win;

        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            if (_current == win)
                Close();
        };
        timer.Start();
    }

    // The frame and the "Monitor N" badge, in a see-through window that closes with the app
    static Window Build(int number)
    {
        var label = new TextBlock { Text = $"Monitor {number}", FontSize = 40, FontWeight = FontWeights.SemiBold };
        label.SetResourceReference(TextBlock.ForegroundProperty, "ThemeOnAccent");
        var badge = new Border
        {
            CornerRadius = new CornerRadius(8), Padding = new Thickness(28, 14, 28, 14), Child = label,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        badge.SetResourceReference(Border.BackgroundProperty, "ThemeAccent");
        var frame = new Border { BorderThickness = new Thickness(6), Child = badge };
        frame.SetResourceReference(Border.BorderBrushProperty, "ThemeAccent");
        var win = new Window
        {
            WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent,
            Topmost = true, ShowInTaskbar = false, ShowActivated = false, ResizeMode = ResizeMode.NoResize,
            Focusable = false, IsHitTestVisible = false, Content = frame,
        };
        if (Application.Current?.MainWindow is { IsLoaded: true } main && main != win)
            win.Owner = main;
        return win;
    }

    static void Close()
    {
        _current?.Close();
        _current = null;
    }

    static RECT? Bounds(string device)
    {
        if (device.Length == 0)
            return null;
        RECT? found = null;
        try
        {
            EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (hMonitor, _, _, _) =>
            {
                var info = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>() };
                if (GetMonitorInfo(hMonitor, ref info) && info.szDevice == device)
                {
                    found = info.rcMonitor;
                    return false;
                }
                return true;
            }, IntPtr.Zero);
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return null;
        }
        return found;
    }

    const int ExStyle = -20, Transparent = 0x20, ToolWindow = 0x80, NoActivate = 0x08000000;
    const uint NoActivateFlag = 0x0010;
    static readonly IntPtr TopMost = new(-1);

    [StructLayout(LayoutKind.Sequential)]
    struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct MONITORINFOEX
    {
        public int cbSize;
        public RECT rcMonitor, rcWork;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szDevice;
    }

    delegate bool MonitorEnumProc(IntPtr hMonitor, IntPtr hdc, IntPtr lprcMonitor, IntPtr dwData);

    [DllImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr lprcClip, MonitorEnumProc lpfnEnum, IntPtr dwData);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFOEX lpmi);

    [DllImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

    [DllImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);
}
