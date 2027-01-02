using System.Text.Json;
using System.Text.Json.Serialization;

namespace IconOrganizer.Core;

public sealed class Preset
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    public Layout Layout { get; set; } = new();
    /// <summary>The preset only holds this part of the desktop.</summary>
    public Part? Part { get; set; }
}

/// <summary>One group or one screen, for saving or applying only that.</summary>
public sealed record Part(string? Group, string? ScreenId);

public enum BoxLabel { BottomLeft, BottomRight, TopLeft, TopRight, None }

public enum BoxLook { Theme, Plain }

/// <summary>How the boxes on the desktop look.</summary>
public sealed class BoxStyle
{
    public BoxLook Look { get; set; }
    public double Fill { get; set; } = 0.12;
    /// <summary>Only for the plain look. Empty for the group's own colour, "accent" for the theme's, or a colour such as "#FFFFFF".</summary>
    public string Color { get; set; } = "";
    public BoxLabel Label { get; set; }
    /// <summary>Resting the mouse on the label of a rolled up group opens it for as long as the mouse stays there.</summary>
    public bool OpenOnHover { get; set; }
    /// <summary>Groups that get no box.</summary>
    public List<string> Hidden { get; set; } = [];
}

/// <summary>Icons of rolled up groups. They are moved off the screens, and everything else acts as if they were at home.</summary>
public sealed class RolledUp
{
    public Dictionary<string, Pt> Home { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public string SetupKey { get; set; } = "";
    /// <summary>The icons really are off the screens now. They are put back while the app isn't running.</summary>
    public bool Parked { get; set; }
    /// <summary>Those that are only away because the page on the desktop doesn't show them, or because another tab is open.</summary>
    public HashSet<string> Paged { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Icons that couldn't go to their home when the app closed, because something else is there: where they went, and the home.</summary>
    public Dictionary<string, Detour> Detours { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Whether "Align icons to grid" was on. Explorer pulls icons back onto the screen when it is.</summary>
    public bool SnapToGrid { get; set; } = true;
}

public readonly record struct Detour(Pt Spot, Pt Home);

public enum NewSetupAction { Ask, FitPrevious, Nothing }

public sealed class AppData
{
    public List<Preset> Presets { get; set; } = [];
    public List<SetupProfile> Setups { get; set; } = [];
    public string ActiveSetupKey { get; set; } = "";
    public NewSetupAction OnNewSetup { get; set; } = NewSetupAction.Ask;
    public bool CloseToTray { get; set; } = true;
    /// <summary>Move icons that are new on the desktop next to others of their Smart Sort group.</summary>
    public bool PlaceNewIcons { get; set; } = true;
    public bool Animate { get; set; } = true;
    public SortOptions Sort { get; set; } = new();
    /// <summary>Categories the user picked by hand, by icon key.</summary>
    public Dictionary<string, string> Overrides { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Groups the user made.</summary>
    public List<CustomGroup> Groups { get; set; } = [];
    /// <summary>New names and colours for the groups the app comes with, by id.</summary>
    public Dictionary<string, GroupLook> GroupLooks { get; set; } = [];
    public List<IconPage> Pages { get; set; } = [];
    /// <summary>The page that is on the desktop; null shows every icon.</summary>
    public string? Page { get; set; }
    public List<FolderBox> Folders { get; set; } = [];
    /// <summary>Double-clicking an empty spot of the desktop hides all icons.</summary>
    public bool DoubleClickHides { get; set; }
    /// <summary>This app hid the icons, so it must show them again when it closes.</summary>
    public bool IconsHidden { get; set; }
    /// <summary>List files on the desktop that weren't changed for this many days.</summary>
    public int LooseDays { get; set; } = 30;
    /// <summary>Files that were moved off the desktop, newest last.</summary>
    public List<FileMove> Moved { get; set; } = [];
    /// <summary>Icons that sorting and presets leave where they are, by key.</summary>
    public HashSet<string> Pinned { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public List<Trigger> Triggers { get; set; } = [];
    /// <summary>Keyboard shortcuts by action, see <see cref="Controller.Actions"/>.</summary>
    public Dictionary<string, string> Hotkeys { get; set; } = [];
    /// <summary>Draw a labelled box around each group on the desktop itself.</summary>
    public bool ShowBoxes { get; set; }
    public BoxStyle Boxes { get; set; } = new();
    /// <summary>Boxes that several groups share.</summary>
    public List<TabBox> Tabs { get; set; } = [];
    public RolledUp Rolled { get; set; } = new();
    /// <summary>List shortcuts that weren't opened for this many months; 0 for none.</summary>
    public int UnusedMonths { get; set; } = 3;
    /// <summary>The user's own colours for the "custom" theme.</summary>
    public Dictionary<string, string> MyColors { get; set; } = [];
    /// <summary>Another theme between two times; null for none.</summary>
    public string? NightTheme { get; set; }
    public TimeOnly NightFrom { get; set; } = new(19, 0);
    public TimeOnly NightTo { get; set; } = new(7, 0);
    public string Theme { get; set; } = "";
    /// <summary>Ask GitHub once a day whether there is a newer version.</summary>
    public bool CheckUpdates { get; set; } = true;
    /// <summary>Keep a copy of all data once a week.</summary>
    public bool WeeklyBackup { get; set; } = true;
    /// <summary>The app is new here, and its guide hasn't been finished or skipped.</summary>
    public bool ShowGuide { get; set; }
    /// <summary>Layouts from before each change, newest last.</summary>
    public List<Layout> Undo { get; set; } = [];

    /// <summary>The user's own groups first, then those the app comes with.</summary>
    [JsonIgnore] public IReadOnlyList<Category> AllGroups => [.. Groups.Select(g => new Category(g.Id, g.Name, g.Color)),
        .. Category.BuiltIn.Select(c => GroupLooks.TryGetValue(c.Id, out var look) ? c with { Name = look.Name ?? c.Name, Color = look.Color ?? c.Color } : c)];
    /// <summary>The groups an icon can be in.</summary>
    [JsonIgnore] public IReadOnlyList<Category> VisibleGroups => AllGroups.Where(g => !IsHidden(g.Id)).ToList();
    public bool IsHidden(string group) => Sort.Categories.Any(c => c.Id == group && c.Hidden);
    public Category GroupOf(string? id) => AllGroups.FirstOrDefault(c => c.Id == id) ?? AllGroups[^1];

    public Preset? PresetById(string? id) => Presets.FirstOrDefault(p => p.Id == id);
    public SetupProfile? SetupByKey(string key) => Setups.FirstOrDefault(s => s.Key == key);
}

/// <summary>Keeps the app's data in one JSON file, with the previous version next to it as a backup.</summary>
public sealed class Store(string folder)
{
    internal static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static string DefaultFolder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "JustAnotherIconOrganizer");

    public string Folder => folder;
    string File => Path.Combine(folder, "data.json");
    string Backup => File + ".bak";

    public AppData Load()
    {
        var data = Read(File);
        if (data is null && System.IO.File.Exists(File))
            System.IO.File.Copy(File, File + ".broken", true);  // keep it, in case it can be repaired by hand
        data ??= Read(Backup) ?? new AppData { ShowGuide = true };
        Normalize(data);
        return data;
    }

    /// <summary>JSON doesn't say how keys are compared, and groups may have come or gone since.</summary>
    internal static void Normalize(AppData data)
    {
        data.Overrides = new Dictionary<string, string>(data.Overrides, StringComparer.OrdinalIgnoreCase);
        data.Rolled.Home = new Dictionary<string, Pt>(data.Rolled.Home, StringComparer.OrdinalIgnoreCase);
        data.Rolled.Paged = new HashSet<string>(data.Rolled.Paged, StringComparer.OrdinalIgnoreCase);
        data.Rolled.Detours = new Dictionary<string, Detour>(data.Rolled.Detours, StringComparer.OrdinalIgnoreCase);
        data.Pinned = new HashSet<string>(data.Pinned, StringComparer.OrdinalIgnoreCase);
        data.Sort.Normalize(data.AllGroups);
    }

    public void Save(AppData data)
    {
        Directory.CreateDirectory(folder);
        var temp = File + ".tmp";
        System.IO.File.WriteAllText(temp, JsonSerializer.Serialize(data, Json));
        if (System.IO.File.Exists(File)) System.IO.File.Replace(temp, File, Backup);
        else System.IO.File.Move(temp, File);
    }

    static AppData? Read(string path)
    {
        try
        {
            return System.IO.File.Exists(path) ? JsonSerializer.Deserialize<AppData>(System.IO.File.ReadAllText(path), Json) : null;
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException) { return null; }
    }
}
