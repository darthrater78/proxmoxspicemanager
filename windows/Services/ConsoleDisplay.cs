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

    // This PC's monitors in the order GTK (and so remote-viewer) numbers them on Windows: display
    // adapters in EnumDisplayDevices order, then the primary swapped into first place.
    public static List<MonitorInfo> ListMonitors()
    {
        var monitors = new List<MonitorInfo>();
        try
        {
            var device = new DISPLAY_DEVICE { cb = Marshal.SizeOf<DISPLAY_DEVICE>() };
            for (uint i = 0; EnumDisplayDevices(null, i, ref device, 0); i++)
            {
                if ((device.StateFlags & AttachedToDesktop) != 0)
                {
                    var mode = new DEVMODE { dmSize = (short)Marshal.SizeOf<DEVMODE>() };
                    if (EnumDisplaySettings(device.DeviceName, CurrentSettings, ref mode))
                        monitors.Add(new MonitorInfo(mode.dmPelsWidth, mode.dmPelsHeight,
                            (device.StateFlags & PrimaryDevice) != 0, device.DeviceName));
                }
                device = new DISPLAY_DEVICE { cb = Marshal.SizeOf<DISPLAY_DEVICE>() };
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return [];
        }
        var primary = monitors.FindIndex(m => m.Primary);
        if (primary > 0)
            (monitors[0], monitors[primary]) = (monitors[primary], monitors[0]);
        return monitors;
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

    const int AttachedToDesktop = 0x1, PrimaryDevice = 0x4, CurrentSettings = -1;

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

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern bool EnumDisplaySettings(string lpszDeviceName, int iModeNum, ref DEVMODE lpDevMode);
}
