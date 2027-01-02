using System.Text.Json.Serialization;

namespace IconOrganizer.Core;

/// <summary>A point in physical pixels.</summary>
public readonly record struct Pt(int X, int Y);

/// <summary>A rectangle in physical pixels.</summary>
public readonly record struct Box(int X, int Y, int W, int H)
{
    [JsonIgnore] public int Right => X + W;
    [JsonIgnore] public int Bottom => Y + H;
    public bool Contains(Pt p) => p.X >= X && p.X < Right && p.Y >= Y && p.Y < Bottom;

    public long DistanceSquared(Pt p)
    {
        long dx = Math.Max(Math.Max(X - p.X, 0), p.X - (Right - 1));
        long dy = Math.Max(Math.Max(Y - p.Y, 0), p.Y - (Bottom - 1));
        return dx * dx + dy * dy;
    }
}

/// <summary>One physical screen. <see cref="Id"/> is the device path, so it survives unplugging and replugging.</summary>
public sealed record Screen
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public Box Bounds { get; init; }
    public Box Work { get; init; }
    public bool Primary { get; init; }
    public int Dpi { get; init; } = 96;

    /// <summary>The model part of the device path. Unlike the full path it stays the same on another port.</summary>
    [JsonIgnore]
    public string Model => Id.Split('#') is { Length: > 1 } parts ? parts[1] : Id;
}

/// <summary>A particular set of screens in a particular arrangement.</summary>
public sealed record DisplaySetup
{
    public List<Screen> Screens { get; init; } = [];

    [JsonIgnore]
    public string Key => string.Join("|", Screens
        .OrderBy(s => s.Id, StringComparer.OrdinalIgnoreCase)
        .ThenBy(s => s.Bounds.X).ThenBy(s => s.Bounds.Y)
        .Select(s => $"{s.Id.ToLowerInvariant()}@{s.Bounds.X},{s.Bounds.Y},{s.Bounds.W}x{s.Bounds.H}/{s.Dpi}"));

    [JsonIgnore] public Screen? Primary => Screens.FirstOrDefault(s => s.Primary) ?? Screens.FirstOrDefault();

    public Screen? ScreenAt(Pt p) => Screens.MinBy(s => s.Bounds.DistanceSquared(p));

    public string Describe() => string.Join(" + ", Screens
        .OrderByDescending(s => s.Primary).ThenBy(s => s.Bounds.X)
        .Select(s => $"{s.Name} {s.Bounds.W}x{s.Bounds.H}"));
}

/// <summary>An icon as it is on the desktop now. Positions are in screen coordinates.</summary>
public sealed record DesktopIcon(string Key, string Name, Pt Pos);

/// <summary>What the desktop looks like at one moment. Renaming means the user is typing a new name for an icon.</summary>
public sealed record DesktopSnapshot(List<DesktopIcon> Icons, Pt Spacing, int IconSize, bool AutoArrange, bool SnapToGrid, bool Renaming = false);

public sealed record SavedIcon(string Key, string Name, Pt Pos);

/// <summary>Icon positions together with the screens they were saved on, so they can be refitted to other screens.</summary>
public sealed record Layout
{
    public DisplaySetup Setup { get; init; } = new();
    public Pt Spacing { get; init; }
    public List<SavedIcon> Icons { get; init; } = [];
    public DateTime SavedAt { get; init; }
    /// <summary>Wallpaper files by screen id that go with this layout; "" is for every screen. Null leaves the wallpaper alone.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Dictionary<string, string>? Wallpaper { get; init; }
    /// <summary>For undo: the app made the change after this by itself.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool Auto { get; init; }
    /// <summary>For undo: the boxes with tabs at that time.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<TabBox>? Tabs { get; init; }

    public static Layout From(DesktopSnapshot snap, DisplaySetup setup, DateTime now) => new()
    {
        Setup = setup,
        Spacing = snap.Spacing,
        Icons = snap.Icons.Select(i => new SavedIcon(i.Key, i.Name, i.Pos)).ToList(),
        SavedAt = now,
    };

    public bool SamePositions(Layout? other) =>
        other is not null && other.Icons.Count == Icons.Count &&
        Icons.ToHashSet().SetEquals(other.Icons);
}
