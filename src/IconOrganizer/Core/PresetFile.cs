using System.Text.Json;

namespace IconOrganizer.Core;

/// <summary>Presets as a file to back up or take to another PC.</summary>
public static class PresetFile
{
    const string Kind = "just-another-icon-organizer-presets";

    sealed record Content(string Kind, int Version, List<Preset> Presets);

    /// <summary>Leaves folder names out: they hold the user's name, and icons are matched by file name on another PC anyway.</summary>
    public static string Export(IEnumerable<Preset> presets) => JsonSerializer.Serialize(new Content(Kind, 1, presets.Select(p => new Preset
    {
        Id = p.Id,
        Name = p.Name,
        Part = p.Part,
        // A wallpaper is a file on this PC.
        Layout = p.Layout with { Wallpaper = null, Icons = p.Layout.Icons.Select(i => i with { Key = i.Key[(i.Key.LastIndexOf('\\') + 1)..] }).ToList() },
    }).ToList()), Store.Json);

    /// <summary>Reads presets, giving them new ids and names that aren't taken. Throws <see cref="InvalidDataException"/> for any other file.</summary>
    public static List<Preset> Import(string json, IEnumerable<string> takenNames)
    {
        Content? content;
        try { content = JsonSerializer.Deserialize<Content>(json, Store.Json); }
        catch (JsonException) { content = null; }
        if (content?.Kind != Kind || content.Presets is null) throw new InvalidDataException("That isn't a preset file from this app");

        var taken = takenNames.ToHashSet(StringComparer.CurrentCultureIgnoreCase);
        var result = new List<Preset>();
        foreach (var p in content.Presets.Where(p => p?.Layout is { Icons.Count: > 0, Setup.Screens.Count: > 0 }))
        {
            var name = string.IsNullOrWhiteSpace(p.Name) ? "Imported" : p.Name.Trim();
            for (var n = 2; !taken.Add(name); n++) name = $"{p.Name} ({n})";
            result.Add(new Preset { Name = name, Part = p.Part, Layout = p.Layout with { Wallpaper = null } });
        }
        return result;
    }
}
