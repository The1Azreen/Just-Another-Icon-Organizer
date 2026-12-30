using System.Text.Json;
using System.Text.Json.Serialization;

namespace IconOrganizer.Core;

public sealed class Preset
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    public Layout Layout { get; set; } = new();
}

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
    public List<Trigger> Triggers { get; set; } = [];
    /// <summary>Keyboard shortcuts by action: "sort", "undo", "open" or "preset:" and the preset's id.</summary>
    public Dictionary<string, string> Hotkeys { get; set; } = [];
    /// <summary>Draw a labelled box around each group on the desktop itself.</summary>
    public bool ShowBoxes { get; set; }
    public string Theme { get; set; } = "";
    /// <summary>Layouts from before each change, newest last.</summary>
    public List<Layout> Undo { get; set; } = [];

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
        data ??= Read(Backup) ?? new AppData();
        data.Overrides = new Dictionary<string, string>(data.Overrides, StringComparer.OrdinalIgnoreCase);
        data.Sort.Normalize();
        return data;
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
