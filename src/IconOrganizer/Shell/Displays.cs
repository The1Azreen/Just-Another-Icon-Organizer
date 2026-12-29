using System.Runtime.InteropServices;
using IconOrganizer.Core;

namespace IconOrganizer.Shell;

/// <summary>Reads the connected screens, in physical pixels.</summary>
public static class Displays
{
    public static DisplaySetup Read()
    {
        var names = FriendlyNames();
        var screens = new List<Screen>();
        EnumDisplayMonitors(0, 0, (handle, _, _, _) =>
        {
            var info = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>() };
            if (!GetMonitorInfo(handle, ref info)) return true;

            var device = new DISPLAY_DEVICE { cb = Marshal.SizeOf<DISPLAY_DEVICE>() };
            var hasDevice = EnumDisplayDevices(info.szDevice, 0, ref device, EDD_GET_DEVICE_INTERFACE_NAME);
            var id = hasDevice && device.DeviceID.Length > 0 ? device.DeviceID : info.szDevice;
            GetDpiForMonitor(handle, 0, out var dpi, out _);

            screens.Add(new Screen
            {
                Id = id,
                Name = names.TryGetValue(id, out var friendly) ? friendly
                    : hasDevice && device.DeviceString.Length > 0 ? device.DeviceString : "Display",
                Bounds = info.rcMonitor.ToBox(),
                Work = info.rcWork.ToBox(),
                Primary = (info.dwFlags & 1) != 0,
                Dpi = dpi == 0 ? 96 : (int)dpi,
            });
            return true;
        }, 0);
        return new DisplaySetup { Screens = screens };
    }

    /// <summary>Device path to the name printed on the monitor, such as "DELL U2723QE".</summary>
    static Dictionary<string, string> FriendlyNames()
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        const uint onlyActive = 2;
        if (GetDisplayConfigBufferSizes(onlyActive, out var pathCount, out var modeCount) != 0) return result;
        var paths = new DISPLAYCONFIG_PATH_INFO[pathCount];
        var modes = new DISPLAYCONFIG_MODE_INFO[modeCount];
        if (QueryDisplayConfig(onlyActive, ref pathCount, paths, ref modeCount, modes, 0) != 0) return result;
        for (var i = 0; i < pathCount; i++)
        {
            var name = new DISPLAYCONFIG_TARGET_DEVICE_NAME
            {
                type = 2,
                size = Marshal.SizeOf<DISPLAYCONFIG_TARGET_DEVICE_NAME>(),
                adapterId = paths[i].targetAdapterId,
                id = paths[i].targetId,
            };
            if (DisplayConfigGetDeviceInfo(ref name) == 0 && !string.IsNullOrWhiteSpace(name.monitorFriendlyDeviceName))
                result[name.monitorDevicePath] = name.monitorFriendlyDeviceName;
        }
        return result;
    }

    const uint EDD_GET_DEVICE_INTERFACE_NAME = 1;

    [StructLayout(LayoutKind.Sequential)]
    struct RECT
    {
        public int L, T, R, B;
        public readonly Box ToBox() => new(L, T, R - L, B - T);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct MONITORINFOEX
    {
        public int cbSize;
        public RECT rcMonitor, rcWork;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szDevice;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct DISPLAY_DEVICE
    {
        public int cb;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
        public uint StateFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
    }

    // DISPLAYCONFIG_PATH_INFO is 72 bytes: a 20-byte source part, a 48-byte target part and flags.
    [StructLayout(LayoutKind.Explicit, Size = 72)]
    struct DISPLAYCONFIG_PATH_INFO
    {
        [FieldOffset(20)] public long targetAdapterId;
        [FieldOffset(28)] public uint targetId;
    }

    [StructLayout(LayoutKind.Sequential, Size = 64)]
    struct DISPLAYCONFIG_MODE_INFO { public uint infoType; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 4)]
    struct DISPLAYCONFIG_TARGET_DEVICE_NAME
    {
        public int type, size;
        public long adapterId;
        public uint id, flags, outputTechnology;
        public ushort edidManufactureId, edidProductCodeId;
        public uint connectorInstance;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string monitorFriendlyDeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string monitorDevicePath;
    }

    delegate bool MonitorEnumProc(nint monitor, nint hdc, nint rect, nint data);

    [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(nint hdc, nint clip, MonitorEnumProc proc, nint data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfo(nint monitor, ref MONITORINFOEX info);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplayDevices(string device, uint index, ref DISPLAY_DEVICE info, uint flags);
    [DllImport("shcore.dll")] static extern int GetDpiForMonitor(nint monitor, int type, out uint x, out uint y);
    [DllImport("user32.dll")] static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
    [DllImport("user32.dll")] static extern int QueryDisplayConfig(uint flags, ref uint pathCount, [Out] DISPLAYCONFIG_PATH_INFO[] paths, ref uint modeCount, [Out] DISPLAYCONFIG_MODE_INFO[] modes, nint topology);
    [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(ref DISPLAYCONFIG_TARGET_DEVICE_NAME request);
}
