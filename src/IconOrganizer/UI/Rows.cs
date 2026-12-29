using System.Windows.Media;
using IconOrganizer.Core;

namespace IconOrganizer.UI;

// What the lists in the main window show. Two-way properties call back when the user picks something else.

sealed record PresetRow(Preset Preset, string Name, string Detail, string When);

sealed record Place(string Name, string? ScreenId, bool Skip);

sealed class GroupRow(CategoryPref pref, int count, List<Place> places, Action<GroupRow> changed)
{
    Place _place = places.FirstOrDefault(p => p.Skip == pref.Skip && (pref.Skip || p.ScreenId == pref.ScreenId)) ?? places[0];
    public CategoryPref Pref => pref;
    public string Name => Category.Get(pref.Id).Name;
    public Brush Color { get; } = DesktopMap.Frozen(Category.Get(pref.Id).Color);
    public int Count => count;
    public List<Place> Places => places;
    public Place Place
    {
        get => _place;
        set
        {
            if (value is null || value == _place) return;
            _place = value;
            (pref.ScreenId, pref.Skip) = (value.ScreenId, value.Skip);
            changed(this);
        }
    }
}

sealed record CategoryChoice(string Name, string? Id);

sealed class IconRow(DesktopIcon icon, Classification kind, ImageSource? image, List<CategoryChoice> choices, Action<string, string?> changed)
{
    readonly CategoryChoice _choice = choices.First(c => c.Id == kind.Category);
    public string Name => icon.Name;
    public string Reason => kind.Reason;
    public ImageSource? Image => image;
    public List<CategoryChoice> Choices => choices;
    public CategoryChoice Choice
    {
        get => _choice;
        set { if (value is not null && value != _choice) changed(icon.Key, value.Id); }
    }
}

sealed record RuleChoice(string Name, SetupRule Rule, string? PresetId = null);

sealed class SetupRow
{
    readonly SetupProfile _profile;
    readonly Action _changed;
    RuleChoice _rule;

    public SetupRow(SetupProfile profile, bool active, IEnumerable<Preset> presets, Action changed)
    {
        (_profile, _changed, Active) = (profile, changed, active);
        Rules =
        [
            new("Put icons back where they were", SetupRule.RestoreLast),
            .. presets.Select(p => new RuleChoice($"Always apply \"{p.Name}\"", SetupRule.UsePreset, p.Id)),
            new("Ask me", SetupRule.Ask),
            new("Leave the icons alone", SetupRule.Nothing),
        ];
        _rule = Rules.FirstOrDefault(r => r.Rule == profile.Rule && (r.PresetId is null || r.PresetId == profile.PresetId)) ?? Rules[0];
    }

    public SetupProfile Profile => _profile;
    public bool Active { get; }
    public List<RuleChoice> Rules { get; }
    public bool CanForget => !Active;
    public bool CanUse => !Active && _profile.Last is not null;
    public string Status => Active ? "in use now" : $"last used {_profile.LastSeen:d MMM yyyy}";
    public Brush StatusColor => DesktopMap.Frozen(Active ? "#FF6FF2" : "#CFC6EA");
    public string Detail => _profile.Setup.Describe() + (_profile.Last is { } l ? $"  ·  {l.Icons.Count} icons remembered" : "  ·  nothing remembered yet");

    public string Name
    {
        get => _profile.Name;
        set
        {
            if (string.IsNullOrWhiteSpace(value) || value == _profile.Name) return;
            _profile.Name = value.Trim();
            _changed();
        }
    }

    public RuleChoice Rule
    {
        get => _rule;
        set
        {
            if (value is null || value == _rule) return;
            _rule = value;
            (_profile.Rule, _profile.PresetId) = (value.Rule, value.PresetId);
            _changed();
        }
    }
}
