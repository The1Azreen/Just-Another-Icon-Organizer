using System.Runtime.InteropServices;
using IconOrganizer.Core;

namespace IconOrganizer.Shell;

/// <summary>Where the mouse is, in screen pixels. Tests replace it so they don't have to move the real one.</summary>
static class Pointer
{
    public static Func<Pt> Read { get; set; } = () => { GetCursorPos(out var at); return new(at.X, at.Y); };
    public static Pt At => Read();

    [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT at);
}
