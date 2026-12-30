using System.Runtime.InteropServices;
using IconOrganizer.Core;
using Forms = System.Windows.Forms;

namespace IconOrganizer.Shell;

/// <summary>
/// Notices a double-click on an empty spot of the desktop. It only listens to the mouse while the desktop is in
/// front, and never sits between the mouse and other programs, so it can't slow a game down.
/// </summary>
sealed class DesktopClicks : Forms.NativeWindow, IDisposable
{
    public event Action? DoubleClicked;
    bool _listening;
    (long At, Pt Spot)? _first;

    public DesktopClicks()
    {
        const int messagesOnly = -3;
        CreateHandle(new Forms.CreateParams { Caption = "Desktop clicks", Parent = messagesOnly });
        DesktopLayer.ForegroundChanged += Look;
        Look();
    }

    void Look()
    {
        var front = DesktopLayer.IsInFront();
        if (front == _listening) return;
        Listen(front);
        _first = null;
        // The click that brought the desktop to the front was over before this could hear it.
        const int leftButton = 1;
        if (front && GetAsyncKeyState(leftButton) != 0) Press();
    }

    void Listen(bool on)
    {
        const int background = 0x100, remove = 0x1;
        var mouse = new Device { UsagePage = 1, Usage = 2, Flags = on ? background : remove, Window = on ? Handle : 0 };
        if (RegisterRawInputDevices([mouse], 1, Marshal.SizeOf<Device>())) _listening = on;
    }

    protected override void WndProc(ref Forms.Message m)
    {
        const int input = 0xFF;
        if (m.Msg == input && IsLeftPress(m.LParam)) Press();
        base.WndProc(ref m);
    }

    static bool IsLeftPress(nint input)
    {
        const uint read = 0x10000003;
        const int mouse = 0, leftDown = 1;
        var header = 8 + 2 * nint.Size;
        var data = new byte[256];
        var size = data.Length;
        return GetRawInputData(input, read, data, ref size, header) > header + 6
            && BitConverter.ToInt32(data) == mouse && (BitConverter.ToUInt16(data, header + 4) & leftDown) != 0;
    }

    void Press()
    {
        var at = Pointer.At;
        var now = Environment.TickCount64;
        var size = Forms.SystemInformation.DoubleClickSize;
        if (_first is { } first && now - first.At <= Forms.SystemInformation.DoubleClickTime
            && Math.Abs(at.X - first.Spot.X) <= size.Width && Math.Abs(at.Y - first.Spot.Y) <= size.Height)
        {
            _first = null;
            if (DesktopLayer.IsEmptySpot(at.X, at.Y)) DoubleClicked?.Invoke();
        }
        else _first = (now, at);
    }

    public void Dispose()
    {
        DesktopLayer.ForegroundChanged -= Look;
        if (_listening) Listen(false);
        DestroyHandle();
    }

    [StructLayout(LayoutKind.Sequential)] struct Device { public ushort UsagePage, Usage; public int Flags; public nint Window; }

    [DllImport("user32.dll")] static extern bool RegisterRawInputDevices(Device[] devices, int count, int size);
    [DllImport("user32.dll")] static extern int GetRawInputData(nint input, uint command, [Out] byte[] data, ref int size, int headerSize);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
}
