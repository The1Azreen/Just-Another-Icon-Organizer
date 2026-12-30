using System.Runtime.InteropServices;
using System.Windows.Media.Imaging;
using IconOrganizer.Core;
using Forms = System.Windows.Forms;

namespace IconOrganizer.Shell;

/// <summary>
/// A picture with transparency that floats on the desktop. Windows keeps the picture, so unlike a
/// transparent WPF window it costs this app almost no memory.
/// </summary>
sealed class LayeredWindow : Forms.NativeWindow, IDisposable
{
    public Action? Clicked { get; set; }
    /// <summary>How far the mouse has dragged the window so far, in pixels. (0, 0) when the drag was called off.</summary>
    public Action<int, int>? Dragging { get; set; }
    public Action<int, int>? Dropped { get; set; }
    /// <summary>The mouse has rested on the window for a moment.</summary>
    public Action? Hovered { get; set; }
    Pt? _from;
    bool _moved;

    public LayeredWindow(string title, bool clickThrough)
    {
        const int popup = unchecked((int)0x80000000), visible = 0x10000000;
        const int layered = 0x80000, transparent = 0x20, toolWindow = 0x80, noActivate = 0x8000000;
        CreateHandle(new Forms.CreateParams { Caption = title, Style = popup | visible, ExStyle = layered | toolWindow | noActivate | (clickThrough ? transparent : 0) });
    }

    /// <summary>Shows a Pbgra32 picture with its top left corner at a point of the desktop.</summary>
    public void Show(BitmapSource picture, int x, int y)
    {
        int w = picture.PixelWidth, h = picture.PixelHeight;
        var info = new BITMAPINFOHEADER { Size = 40, Width = w, Height = -h, Planes = 1, BitCount = 32 };
        var dc = CreateCompatibleDC(0);
        var bitmap = CreateDIBSection(dc, ref info, 0, out var bits, 0, 0);
        try
        {
            if (bitmap == 0) return;
            picture.CopyPixels(new System.Windows.Int32Rect(0, 0, w, h), bits, w * h * 4, w * 4);
            var old = SelectObject(dc, bitmap);
            POINT at = new() { X = x, Y = y }, zero = default;
            var size = new SIZE { W = w, H = h };
            var blend = 255 << 16 | 1 << 24;  // no extra fading, use the picture's own transparency
            UpdateLayeredWindow(Handle, 0, ref at, ref size, dc, ref zero, 0, ref blend, 2);
            SelectObject(dc, old);
        }
        finally
        {
            Native.DeleteObject(bitmap);
            DeleteDC(dc);
        }
    }

    public void MoveTo(int x, int y)
    {
        const uint noSize = 0x1, noOrder = 0x4, noActivate = 0x10;
        SetWindowPos(Handle, 0, x, y, 0, 0, noSize | noOrder | noActivate);
    }

    (int X, int Y) Distance()
    {
        var at = Pointer.At;
        return (at.X - _from!.Value.X, at.Y - _from.Value.Y);
    }

    void Press()
    {
        (_from, _moved) = (Pointer.At, false);
        SetCapture(Handle);
    }

    void Move()
    {
        if (_from is null)
        {
            const uint hover = 1;
            var track = new Track { Size = Marshal.SizeOf<Track>(), Flags = hover, Window = Handle, Time = 400 };
            if (Hovered is not null) TrackMouseEvent(ref track);
            return;
        }
        var (x, y) = Distance();
        _moved |= Dragging is not null && Math.Max(Math.Abs(x), Math.Abs(y)) > 6;
        if (_moved) Dragging?.Invoke(x, y);
    }

    void Release()
    {
        if (_from is null) return;  // the press was somewhere else, or the drag was called off
        if (!_moved)
        {
            _from = null;
            ReleaseCapture();
            Clicked?.Invoke();
            return;
        }
        var (x, y) = Distance();
        _from = null;  // before the capture ends, because losing it otherwise means the drag was called off
        ReleaseCapture();
        Dropped?.Invoke(x, y);
    }

    protected override void WndProc(ref Forms.Message m)
    {
        const int setCursor = 0x20, mouseActivate = 0x21, mouseMove = 0x200, leftDown = 0x201, leftUp = 0x202, captureLost = 0x215, hovered = 0x2A1;
        switch (m.Msg)
        {
            case mouseActivate: m.Result = 3; return;  // take the click without coming to the front
            case setCursor: Forms.Cursor.Current = Forms.Cursors.Hand; m.Result = 1; return;
            case leftDown: Press(); return;
            case mouseMove: Move(); return;
            case leftUp: Release(); return;
            case hovered: if (_from is null) Hovered?.Invoke(); return;
            case captureLost when _from is not null:
                _from = null;
                if (_moved) Dragging?.Invoke(0, 0);
                return;
        }
        base.WndProc(ref m);
    }

    public void Dispose() => DestroyHandle();

    [StructLayout(LayoutKind.Sequential)] struct Track { public int Size; public uint Flags; public nint Window; public int Time; }

    [StructLayout(LayoutKind.Sequential)]
    struct BITMAPINFOHEADER
    {
        public int Size, Width, Height;
        public short Planes, BitCount;
        public int Compression, SizeImage, XPels, YPels, Used, Important, Colors;
    }

    [DllImport("user32.dll")] static extern nint SetCapture(nint window);
    [DllImport("user32.dll")] static extern bool ReleaseCapture();
    [DllImport("user32.dll")] static extern bool TrackMouseEvent(ref Track track);
    [DllImport("user32.dll")] static extern bool SetWindowPos(nint window, nint after, int x, int y, int w, int h, uint flags);
    [DllImport("gdi32.dll")] static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(nint dc);
    [DllImport("gdi32.dll")] static extern nint SelectObject(nint dc, nint item);
    [DllImport("gdi32.dll")] static extern nint CreateDIBSection(nint dc, ref BITMAPINFOHEADER info, uint usage, out nint bits, nint section, uint offset);
    [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(nint window, nint screen, ref POINT at, ref SIZE size, nint source, ref POINT from, uint key, ref int blend, uint flags);
}
