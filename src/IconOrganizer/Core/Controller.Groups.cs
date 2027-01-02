namespace IconOrganizer.Core;

/// <summary>Groups the user made, and icons that are pinned in place.</summary>
public sealed partial class Controller
{
    static readonly string[] GroupColors = ["#7CF5B0", "#FF8A5C", "#6DE0F6", "#FF6FF2", "#F7C948", "#4FA8FF", "#FF5F6D", "#B8E04A"];

    public CustomGroup AddGroup()
    {
        var name = "New group";
        for (var n = 2; Data.Groups.Any(g => g.Name == name); n++) name = $"New group {n}";
        var group = new CustomGroup
        {
            Name = name, Rules = [new()],
            Color = GroupColors.FirstOrDefault(c => Data.Groups.All(g => g.Color != c)) ?? GroupColors[Data.Groups.Count % GroupColors.Length],
        };
        Data.Groups.Add(group);
        Data.Sort.Categories.Insert(0, new CategoryPref { Id = group.Id });
        GroupsChanged();
        return group;
    }

    public void DeleteGroup(CustomGroup group)
    {
        Data.Groups.Remove(group);
        foreach (var key in Data.Overrides.Where(o => o.Value == group.Id).Select(o => o.Key).ToList()) Data.Overrides.Remove(key);
        Data.Boxes.Hidden.Remove(group.Id);
        foreach (var page in Data.Pages) page.Groups.Remove(group.Id);
        foreach (var box in Data.Tabs.Where(t => t.Groups.Remove(group.Id) && t.Groups.Count < 2)) box.Place = null;
        Said?.Invoke($"Deleted the group \"{group.Name}\"", false);
        GroupsChanged();
    }

    /// <summary>A group, its rules or the order of the groups changed, so icons may belong elsewhere now.</summary>
    public void GroupsChanged()
    {
        Data.Sort.Normalize(Data.AllGroups);
        Reclassify();
        Save();
        Changed?.Invoke();
        _ = UnrollLooseAsync();
    }

    public bool IsPinned(string key) => Data.Pinned.Contains(key);

    /// <summary>Pins an icon where it is, or lets it go again. Sorting and presets don't move pinned icons.</summary>
    public async Task TogglePinAsync(string key)
    {
        var name = Desktop.Icons.FirstOrDefault(i => i.Key.Equals(key, StringComparison.OrdinalIgnoreCase))?.Name ?? "The icon";
        var pin = Data.Pinned.Add(key);
        if (!pin) Data.Pinned.Remove(key);
        Save();
        if (pin && IsAway(key)) await UnrollAsync([key]);  // a pinned icon doesn't hide with its group
        Said?.Invoke(pin ? $"Pinned \"{name}\" where it is" : $"\"{name}\" can move again", false);
        Changed?.Invoke();
    }

    /// <summary>Pins every icon of a group where it is, or lets them all go when they already are.</summary>
    public async Task TogglePinGroupAsync(string group)
    {
        var keys = Desktop.Icons.Select(i => i.Key).Where(k => CategoryOf(k) == group).ToList();
        if (keys.Count == 0) return;
        var pin = !keys.All(IsPinned);
        if (pin) Data.Pinned.UnionWith(keys);
        else Data.Pinned.ExceptWith(keys);
        Save();
        if (pin && keys.Where(IsAway).ToList() is { Count: > 0 } away) await UnrollAsync(away);
        var name = Data.GroupOf(group).Name;
        Said?.Invoke(pin ? $"Pinned {name} where it is ({keys.Count} icons)" : $"{name} can move again", false);
        Changed?.Invoke();
    }

    /// <summary>
    /// Fits a layout around the pinned icons. Those stay where they are, or after a screen change go to the
    /// places they had on these screens. A pinned icon without such a place moves like any other.
    /// </summary>
    Placement PlanAroundPins(Layout layout, Layout? homes)
    {
        if (Data.Pinned.Count == 0) return LayoutFitter.Fit(layout, Setup, Desktop);
        var places = homes?.Icons.DistinctBy(i => i.Key, StringComparer.OrdinalIgnoreCase).ToDictionary(i => i.Key, i => i.Pos, StringComparer.OrdinalIgnoreCase);
        var pinned = Desktop.Icons.Where(i => IsPinned(i.Key) && (places is null || places.ContainsKey(i.Key)))
            .ToDictionary(i => i.Key, i => places?[i.Key] ?? i.Pos, StringComparer.OrdinalIgnoreCase);
        var desktop = Desktop with { Icons = Desktop.Icons.Select(i => pinned.TryGetValue(i.Key, out var p) ? i with { Pos = p } : i).ToList() };
        var plan = LayoutFitter.Fit(layout, Setup, desktop, pinned.ContainsKey);
        if (places is not null) foreach (var (key, pos) in pinned) plan.Targets[key] = pos;
        return plan;
    }
}
