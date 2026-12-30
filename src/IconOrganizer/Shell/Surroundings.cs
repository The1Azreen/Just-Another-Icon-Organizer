using System.Runtime.InteropServices;

namespace IconOrganizer.Shell;

/// <summary>Things outside the desktop that can switch the layout: networks, controllers and power.</summary>
static class Surroundings
{
    /// <summary>Names of the networks this PC is connected to. For Wi-Fi that is normally the name of the Wi-Fi.</summary>
    public static HashSet<string> Networks()
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        object? manager = null;
        try
        {
            manager = Activator.CreateInstance(Type.GetTypeFromCLSID(new("DCB00C01-570F-4A9B-8D69-199FDBA5723B"), true)!);
            const int connected = 1;
            foreach (dynamic network in ((dynamic)manager!).GetNetworks(connected)) names.Add((string)network.GetName());
        }
        catch (Exception e) when (e is COMException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException or InvalidCastException) { System.Diagnostics.Trace.WriteLine($"Can't read the networks: {e.Message}"); }
        finally { if (manager is not null) Marshal.ReleaseComObject(manager); }
        return names;
    }

    public static bool IsGamepadConnected()
    {
        const int hid = 2, info = 0x2000000b;
        var size = Marshal.SizeOf<Device>();
        uint count = 0;
        if (GetRawInputDeviceList(null, ref count, size) != 0 || count == 0) return false;
        var devices = new Device[count];
        if (GetRawInputDeviceList(devices, ref count, size) is var found && found < 0) return false;
        foreach (var device in devices.Take(found).Where(d => d.Type == hid))
        {
            var about = new DeviceInfo { Size = Marshal.SizeOf<DeviceInfo>() };
            var room = about.Size;
            const int generic = 1, joystick = 4, gamepad = 5;
            if (GetRawInputDeviceInfo(device.Handle, info, ref about, ref room) > 0 && about is { UsagePage: generic, Usage: joystick or gamepad }) return true;
        }
        return false;
    }

    public static bool IsOnBattery() => System.Windows.Forms.SystemInformation.PowerStatus.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Offline;

    [StructLayout(LayoutKind.Sequential)] struct Device { public nint Handle; public int Type; }

    /// <summary>RID_DEVICE_INFO as it is for devices that aren't a mouse or keyboard.</summary>
    [StructLayout(LayoutKind.Sequential, Size = 32)] struct DeviceInfo { public int Size, Type, Vendor, Product, Version; public ushort UsagePage, Usage; }

    [DllImport("user32.dll")] static extern int GetRawInputDeviceList([Out] Device[]? devices, ref uint count, int size);
    [DllImport("user32.dll", EntryPoint = "GetRawInputDeviceInfoW")] static extern int GetRawInputDeviceInfo(nint device, uint what, ref DeviceInfo info, ref int size);
}
