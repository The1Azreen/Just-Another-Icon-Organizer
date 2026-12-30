namespace IconOrganizer.Tests;

/// <summary>A 4K main screen at 200% with a 1440p screen at 125% on its left, as measured on a real desktop.</summary>
static class TestData
{
    /// <summary>Deletes a test's data folder. Work the app does in the background may still be saving to it.</summary>
    public static void Remove(string folder)
    {
        for (var attempt = 0; Directory.Exists(folder); attempt++)
            try { Directory.Delete(folder, true); }
            catch (Exception e) when (attempt < 50 && e is (IOException or UnauthorizedAccessException)) { Thread.Sleep(20); }
    }

    public static readonly Pt Spacing = new(152, 220);

    public static readonly Screen Main = new()
    {
        Id = @"\\?\DISPLAY#AAA0001#7&1&0&UID768#{x}", Name = "Main", Primary = true, Dpi = 192,
        Bounds = new(0, 0, 3840, 2160), Work = new(0, 0, 3840, 2064),
    };
    public static readonly Screen Side = new()
    {
        Id = @"\\?\DISPLAY#BBB0002#7&1&0&UID776#{x}", Name = "Side", Dpi = 120,
        Bounds = new(-2560, 0, 2560, 1440), Work = new(-2560, 0, 2560, 1380),
    };

    public static readonly DisplaySetup Both = new() { Screens = [Main, Side] };
    public static readonly DisplaySetup MainOnly = new() { Screens = [Main] };

    public static DesktopIcon Icon(string name, int x, int y) => new($@"C:\Desktop\{name}.lnk", name, new(x, y));
    public static DesktopSnapshot Desktop(params DesktopIcon[] icons) => new([.. icons], Spacing, 53, false, true);
    public static Layout Save(DisplaySetup setup, params DesktopIcon[] icons) =>
        Layout.From(Desktop(icons), setup, new DateTime(2026, 1, 1));
}
