using System.Runtime.InteropServices;
using System.Windows.Media.Imaging;
using Forms = System.Windows.Forms;

namespace IconOrganizer.Shell;

/// <summary>
/// A picture with transparency that floats on the desktop. Windows keeps the picture, so unlike a
/// transparent WPF window it costs this app almost no memory.
/// </summary>
sealed class LayeredWindow : Forms.NativeWindow, IDisposable
{
    public Action? Clicked { get; set; }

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

    protected override void WndProc(ref Forms.Message m)
    {
        const int setCursor = 0x20, mouseActivate = 0x21, leftUp = 0x202;
        switch (m.Msg)
        {
            case mouseActivate: m.Result = 3; return;  // take the click without coming to the front
            case setCursor: Forms.Cursor.Current = Forms.Cursors.Hand; m.Result = 1; return;
            case leftUp: Clicked?.Invoke(); return;
        }
        base.WndProc(ref m);
    }

    public void Dispose() => DestroyHandle();

    [StructLayout(LayoutKind.Sequential)]
    struct BITMAPINFOHEADER
    {
        public int Size, Width, Height;
        public short Planes, BitCount;
        public int Compression, SizeImage, XPels, YPels, Used, Important, Colors;
    }

    [DllImport("gdi32.dll")] static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(nint dc);
    [DllImport("gdi32.dll")] static extern nint SelectObject(nint dc, nint item);
    [DllImport("gdi32.dll")] static extern nint CreateDIBSection(nint dc, ref BITMAPINFOHEADER info, uint usage, out nint bits, nint section, uint offset);
    [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(nint window, nint screen, ref POINT at, ref SIZE size, nint source, ref POINT from, uint key, ref int blend, uint flags);
}
