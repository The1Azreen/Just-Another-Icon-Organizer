using System.Text.Json;
using System.Text.RegularExpressions;

namespace IconOrganizer.Core;

/// <summary>Groups, rules and colours as a file, for a friend or another PC.</summary>
public static partial class SetupFile
{
    const string Kind = "just-another-icon-organizer-setup";

    public sealed record Content(string Kind, int Version, List<CustomGroup>? Groups, Dictionary<string, GroupLook>? Looks, Dictionary<string, string>? Colors);

    /// <summary>Folders inside the user's own folder are written so that they fit anyone and don't give the user's name away.</summary>
    public static string Export(AppData data)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string Anyone(string path) => home.Length == 0 ? path : path.Replace(home, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
        return JsonSerializer.Serialize(new Content(Kind, 1,
            data.Groups.Select(g => new CustomGroup
            {
                Id = g.Id, Name = g.Name, Color = g.Color, MoveTo = Anyone(g.MoveTo),
                Rules = g.Rules.Select(r => new GroupRule { Kind = r.Kind, Text = Anyone(r.Text) }).ToList(),
            }).ToList(), data.GroupLooks, data.MyColors), Store.Json);
    }

    /// <summary>Throws <see cref="InvalidDataException"/> for any other file.</summary>
    public static Content Read(string json)
    {
        Content? content;
        try { content = JsonSerializer.Deserialize<Content>(json, Store.Json); }
        catch (JsonException) { content = null; }
        if (content?.Kind != Kind) throw new InvalidDataException("That isn't a setup file from this app");
        static bool Color(string? c) => c is not null && ColorCode().IsMatch(c);
        var groups = (content.Groups ?? []).Where(g => !string.IsNullOrWhiteSpace(g?.Name)).ToList();
        foreach (var g in groups)
        {
            g.Rules = (g.Rules ?? []).Where(r => !string.IsNullOrWhiteSpace(r?.Text)).ToList();
            g.MoveTo ??= "";
            if (!Color(g.Color)) g.Color = new CustomGroup().Color;
        }
        var looks = (content.Looks ?? []).Where(l => l.Value is not null && Category.BuiltIn.Any(c => c.Id == l.Key))
            .ToDictionary(l => l.Key, l => new GroupLook { Name = string.IsNullOrWhiteSpace(l.Value.Name) ? null : l.Value.Name, Color = Color(l.Value.Color) ? l.Value.Color : null });
        return new(Kind, 1, groups, looks, (content.Colors ?? []).Where(c => Color(c.Value)).ToDictionary());
    }

    [GeneratedRegex("^#[0-9A-Fa-f]{6}$")] private static partial Regex ColorCode();
}

public sealed partial class Controller
{
    /// <summary>Adds what is in a setup file. A group with a name that is already there gets the rules it doesn't have yet.</summary>
    public void ImportSetup(SetupFile.Content content, bool colors)
    {
        foreach (var from in content.Groups ?? [])
        {
            var group = Data.Groups.FirstOrDefault(g => g.Name.Equals(from.Name.Trim(), StringComparison.CurrentCultureIgnoreCase));
            if (group is null)
            {
                Data.Groups.Add(group = new() { Name = from.Name.Trim(), Color = from.Color });
                Data.Sort.Categories.Insert(Math.Min(Data.Groups.Count - 1, Data.Sort.Categories.Count), new() { Id = group.Id });
            }
            if (group.MoveTo.Length == 0) group.MoveTo = from.MoveTo;
            group.Rules.RemoveAll(r => r.Text.Length == 0);
            group.Rules.AddRange(from.Rules.Where(r => !group.Rules.Any(o => o.Kind == r.Kind && o.Text.Equals(r.Text, StringComparison.OrdinalIgnoreCase))));
        }
        foreach (var (id, look) in content.Looks ?? [])
        {
            if (!Data.GroupLooks.TryGetValue(id, out var mine)) Data.GroupLooks[id] = mine = new();
            (mine.Name, mine.Color) = (look.Name ?? mine.Name, look.Color ?? mine.Color);
        }
        if (colors && content.Colors is { Count: > 0 } picked) Data.MyColors = new(picked);
        GroupsChanged();
    }
}
