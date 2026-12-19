using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ProxmoxSpiceManager.Services;

// Device: the display's name (\\.\DISPLAY1), to find where it is on the desktop (MonitorOutline)
public record MonitorInfo(int Width, int Height, bool Primary, string Device = "");

// Console display: full-screen monitor, opening full screen, display memory.
// remote-viewer picks the full-screen monitor from its own settings file, never from the .vv:
// "monitor-mapping=1:N;" (guest display 1 on client monitor N, 1-based) in the group named
// after the VM's UUID, else in [fallback]. It reads the file when it starts and writes its copy
// back when it quits, saving the monitor a full-screen console closed on under the VM's UUID;
// so the choice is written just before each console opens. Same rules as the Linux app.
public static partial class ConsoleDisplay
{
    // GLib's g_get_user_config_dir() on Windows is the local AppData folder
    public static string SettingsPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "virt-viewer", "settings");

    // This PC's monitors numbered as remote-viewer numbers them. Its GTK 3 (since 3.22, so every
    // Windows build of virt-viewer in years) does it in gdk/win32/gdkmonitor-win32.c, and this is the
    // same steps: the monitor devices SetupAPI lists, in its order (roughly the order Windows first
    // saw them: neither the desktop's left-to-right nor Windows' own Display numbers); each desktop
    // monitor, in EnumDisplayMonitors order, fills the device it is attached to and the primary is
    // swapped into first place; devices no desktop monitor uses are dropped. A PC with no monitor
    // devices (a VM, some remote sessions) gets one per desktop monitor instead, as GTK does.
    public static List<MonitorInfo> ListMonitors()
    {
        try
        {
            var devices = MonitorDevicePaths();
            var monitors = Place(devices.Select(path => new Slot(path)).ToList(), madeUp: devices.Count == 0);
            return monitors.Count == 0 && devices.Count > 0 ? Place([], madeUp: true) : monitors;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return [];
        }
    }

    // A monitor device GTK knows about; Info stays null unless a desktop monitor is attached to it
    sealed class Slot(string path)
    {
        public string Path { get; } = path;
        public MonitorInfo? Info { get; set; }
    }

    // GTK's enum_monitor for each desktop monitor, then prune_monitors
    static List<MonitorInfo> Place(List<Slot> slots, bool madeUp)
    {
        foreach (var (device, primary) in DesktopMonitors())
        {
            var info = Describe(device, primary);
            if (info == null)
                continue;
            if (madeUp)
            {
                slots.Add(new Slot("") { Info = info });
                SwapToFront(slots, slots.Count - 1, primary);
                continue;
            }
            foreach (var path in AttachedMonitorPaths(device))
            {
                var i = slots.FindIndex(slot => slot.Path == path);
                if (i < 0)
                    continue;
                slots[i].Info = info;
                SwapToFront(slots, i, primary);
            }
        }
        return slots.Where(slot => slot.Info != null).Select(slot => slot.Info!).ToList();
    }

    static void SwapToFront(List<Slot> slots, int i, bool primary)
    {
        if (primary && i != 0)
            (slots[0], slots[i]) = (slots[i], slots[0]);
    }

    // The display adapter (\\.\DISPLAYn) a desktop monitor shows, with its size in pixels
    static MonitorInfo? Describe(string device, bool primary)
    {
        var mode = new DEVMODE { dmSize = (short)Marshal.SizeOf<DEVMODE>() };
        return EnumDisplaySettings(device, CurrentSettings, ref mode)
            ? new MonitorInfo(mode.dmPelsWidth, mode.dmPelsHeight, primary, device)
            : null;
    }

    // Desktop monitors in EnumDisplayMonitors order: the adapter each shows, and whether it is the primary
    static List<(string Device, bool Primary)> DesktopMonitors()
    {
        var found = new List<(string, bool)>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (handle, _, _, _) =>
        {
            var info = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>() };
            if (GetMonitorInfo(handle, ref info))
                found.Add((info.szDevice, (info.dwFlags & MonitorInfoPrimary) != 0));
            return true;
        }, IntPtr.Zero);
        return found;
    }

    // The interface paths of the monitors attached to one adapter, if it is on the desktop
    static List<string> AttachedMonitorPaths(string device)
    {
        var paths = new List<string>();
        var adapter = NewDisplayDevice();
        for (uint a = 0; EnumDisplayDevices(null, a, ref adapter, EddGetDeviceInterfaceName); a++, adapter = NewDisplayDevice())
        {
            if ((adapter.StateFlags & AttachedToDesktop) == 0 || adapter.DeviceName != device)
                continue;
            var monitor = NewDisplayDevice();
            for (uint m = 0; EnumDisplayDevices(adapter.DeviceName, m, ref monitor, EddGetDeviceInterfaceName); m++, monitor = NewDisplayDevice())
                paths.Add(monitor.DeviceID.ToLowerInvariant());
            break;
        }
        return paths;
    }

    static DISPLAY_DEVICE NewDisplayDevice() => new() { cb = Marshal.SizeOf<DISPLAY_DEVICE>() };

    // SetupAPI's present monitor devices, as GTK builds their interface paths:
    // \\?\display#abc1234#5&...&uid4352#{e6f07b5f-...}, lower case
    static List<string> MonitorDevicePaths()
    {
        var paths = new List<string>();
        var monitorInterface = MonitorInterface;
        var set = SetupDiGetClassDevs(ref monitorInterface, IntPtr.Zero, IntPtr.Zero, DigcfPresent | DigcfDeviceInterface);
        if (set == InvalidHandle)
            return paths;
        try
        {
            var data = new SP_DEVINFO_DATA { cbSize = Marshal.SizeOf<SP_DEVINFO_DATA>() };
            var id = new char[512];
            for (uint i = 0; SetupDiEnumDeviceInfo(set, i, ref data); i++)
            {
                if (SetupDiGetDeviceInstanceId(set, ref data, id, id.Length, out var length) && length > 1)
                {
                    var instance = new string(id, 0, length - 1).Replace('\\', '#');
                    paths.Add($"\\\\?\\{instance}#{{{MonitorInterface}}}".ToLowerInvariant());
                }
                data = new SP_DEVINFO_DATA { cbSize = Marshal.SizeOf<SP_DEVINFO_DATA>() };
            }
        }
        finally
        {
            SetupDiDestroyDeviceInfoList(set);
        }
        return paths;
    }

    public static string MonitorLabel(int number, IReadOnlyList<MonitorInfo> monitors)
    {
        if (number >= 1 && number <= monitors.Count)
        {
            var m = monitors[number - 1];
            return $"Monitor {number} · {m.Width}×{m.Height}{(m.Primary ? " · main" : "")}";
        }
        return $"Monitor {number}";
    }

    static readonly int[] MemorySteps = [16, 32, 64, 128, 256, 512];

    // Proxmox Display → Memory (MiB) for a SPICE (qxl) guest to reach width×height: about 2.7x
    // one 32-bit frame per guest display, rounded up to the next step Proxmox offers. A starting
    // point from screen size (64 MiB carries 3072×1920, a 24 MB frame). Same as the Linux app.
    public static int DisplayMemoryMb(int width, int height, int displays = 1)
    {
        var need = width * (double)height * 4 / 1024 / 1024 * 2.7 * displays;
        foreach (var step in MemorySteps)
            if (step >= need)
                return step;
        return MemorySteps[^1];
    }

    public static readonly (int Width, int Height, string Name)[] CommonResolutions =
    [
        (1920, 1080, "Full HD"), (2560, 1080, "ultra-wide"), (2560, 1440, "QHD"),
        (3440, 1440, "ultra-wide"), (3840, 1600, "ultra-wide"), (3840, 2160, "4K"),
        (5120, 1440, "super ultra-wide"), (5120, 2160, "5K ultra-wide"),
    ];

    // Set key=value in [group] of a GLib key file, keeping every other line as it is
    public static void SetKeyfileValue(string path, string group, string key, string value)
    {
        var lines = File.Exists(path) ? File.ReadAllLines(path).ToList() : [];
        var start = lines.FindIndex(l => l.Trim() == $"[{group}]");
        if (start < 0)
        {
            if (lines.Count > 0 && lines[^1].Trim().Length > 0)
                lines.Add("");
            lines.Add($"[{group}]");
            lines.Add($"{key}={value}");
        }
        else
        {
            var end = lines.FindIndex(start + 1, l => l.TrimStart().StartsWith('['));
            if (end < 0) end = lines.Count;
            var found = -1;
            var last = start;
            for (var i = start + 1; i < end; i++)
            {
                if (lines[i].Split('=', 2)[0].Trim() == key)
                    found = i;
                if (lines[i].Trim().Length > 0)
                    last = i;
            }
            if (found >= 0)
                lines[found] = $"{key}={value}";
            else
                lines.Insert(last + 1, $"{key}={value}");
        }
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = Path.Combine(Path.GetDirectoryName(path)!, ".settings-" + Path.GetRandomFileName());
        File.WriteAllText(tmp, string.Join("\n", lines) + "\n");
        File.Move(tmp, path, overwrite: true);
    }

    // The VM's SMBIOS UUID (what remote-viewer names its settings group after), from Proxmox's
    // VM config "smbios1: uuid=...,", lower-case; null if it has none
    public static string? VmUuid(JsonElement config)
    {
        if (config.ValueKind != JsonValueKind.Object || !config.TryGetProperty("smbios1", out var smbios)
            || smbios.ValueKind != JsonValueKind.String)
            return null;
        var m = UuidPattern().Match(smbios.GetString() ?? "");
        return m.Success ? m.Groups[1].Value.ToLowerInvariant() : null;
    }

    [GeneratedRegex("(?:^|,)uuid=([0-9a-fA-F-]{36})(?:,|$)")]
    private static partial Regex UuidPattern();

    // Write the full-screen monitor into remote-viewer's settings just before it starts: the app
    // default under [fallback], this VM's choice under its UUID. 0 (Automatic) leaves that entry
    // as remote-viewer last saved it.
    public static void Apply(int appMonitor, int vmMonitor, string? uuid, string? path = null)
    {
        path ??= SettingsPath;
        if (appMonitor > 0)
            SetKeyfileValue(path, "fallback", "monitor-mapping", $"1:{appMonitor};");
        if (vmMonitor > 0 && uuid != null)
            SetKeyfileValue(path, uuid, "monitor-mapping", $"1:{vmMonitor};");
    }

    const int AttachedToDesktop = 0x1, CurrentSettings = -1, MonitorInfoPrimary = 0x1;
    const uint EddGetDeviceInterfaceName = 0x1, DigcfPresent = 0x2, DigcfDeviceInterface = 0x10;
    static readonly IntPtr InvalidHandle = new(-1);
    // GUID_DEVINTERFACE_MONITOR
    static readonly Guid MonitorInterface = new("e6f07b5f-ee97-4a90-b076-33f57bf4eaa7");

    [StructLayout(LayoutKind.Sequential)]
    struct SP_DEVINFO_DATA
    {
        public int cbSize;
        public Guid ClassGuid;
        public uint DevInst;
        public IntPtr Reserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct MONITORINFOEX
    {
        public int cbSize;
        public RECT rcMonitor, rcWork;
        public int dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szDevice;
    }

    delegate bool MonitorEnumProc(IntPtr monitor, IntPtr hdc, IntPtr rect, IntPtr data);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct DISPLAY_DEVICE
    {
        public int cb;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
        public int StateFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct DEVMODE
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
        public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
        public int dmFields;
        public int dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
        public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
        public short dmLogPixels;
        public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
        public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2;
        public int dmPanningWidth, dmPanningHeight;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern bool EnumDisplayDevices(string? lpDevice, uint iDevNum, ref DISPLAY_DEVICE lpDisplayDevice, uint dwFlags);

    [DllImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc callback, IntPtr data);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFOEX info);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, EntryPoint = "SetupDiGetClassDevsW")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern IntPtr SetupDiGetClassDevs(ref Guid classGuid, IntPtr enumerator, IntPtr parent, uint flags);

    [DllImport("setupapi.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern bool SetupDiEnumDeviceInfo(IntPtr set, uint index, ref SP_DEVINFO_DATA data);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, EntryPoint = "SetupDiGetDeviceInstanceIdW")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern bool SetupDiGetDeviceInstanceId(IntPtr set, ref SP_DEVINFO_DATA data, char[] id, int size, out int required);

    [DllImport("setupapi.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern bool EnumDisplaySettings(string lpszDeviceName, int iModeNum, ref DEVMODE lpDevMode);
}
