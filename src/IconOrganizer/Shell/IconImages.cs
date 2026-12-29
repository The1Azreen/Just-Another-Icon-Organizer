using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace IconOrganizer.Shell;

public static class IconImages
{
    /// <summary>The icon Explorer shows for a desktop item, or null. The image can be used from any thread.</summary>
    public static BitmapSource? Load(string key, int size)
    {
        nint bitmap = 0;
        try
        {
            Native.SHCreateItemFromParsingName(key, 0, typeof(IShellItemImageFactory).GUID, out var factory);
            const int iconOnly = 4;  // thumbnails could download cloud files
            if (factory.GetImage(new SIZE { W = size, H = size }, iconOnly, out bitmap) < 0 || bitmap == 0) return null;
            var image = Imaging.CreateBitmapSourceFromHBitmap(bitmap, 0, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            image.Freeze();
            return image;
        }
        catch (Exception e) when (e is COMException or IOException or UnauthorizedAccessException or ArgumentException) { return null; }
        finally { if (bitmap != 0) Native.DeleteObject(bitmap); }
    }
}
