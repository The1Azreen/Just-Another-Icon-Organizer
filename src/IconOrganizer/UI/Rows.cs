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

sealed record LayoutChoice(string Name, Layout Layout);

sealed class SetupRow : System.ComponentModel.INotifyPropertyChanged
{
    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
    readonly Action<Layout> _show;
    LayoutChoice? _pick;
    readonly SetupProfile _profile;
    readonly Action _changed;
    RuleChoice _rule;

    public SetupRow(SetupProfile profile, bool active, IEnumerable<Preset> presets, Layout? picked, Action changed, Action<Layout> show)
    {
        (_profile, _changed, _show, Active) = (profile, changed, show, active);
        if (profile.Last is { } last) Layouts.Add(new($"Latest: {Describe(last)}", last));
        Layouts.AddRange(Enumerable.Reverse(profile.History).Select(h => new LayoutChoice(Describe(h), h)));
        _pick = Layouts.FirstOrDefault(l => l.Layout == picked) ?? Layouts.FirstOrDefault();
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
    /// <summary>The latest layout of the screens in use is what's on the desktop already.</summary>
    public bool CanUse => _pick is not null && !(Active && _pick.Layout == _profile.Last);
    public List<LayoutChoice> Layouts { get; } = [];
    static string Describe(Layout l) => $"{l.SavedAt:d MMM yyyy HH:mm}, {l.Icons.Count} icons";

    public LayoutChoice? Picked
    {
        get => _pick;
        set
        {
            if (value is null || value == _pick) return;
            _pick = value;
            PropertyChanged?.Invoke(this, new(nameof(CanUse)));
            _show(value.Layout);
        }
    }
    public string Status => Active ? "in use now" : $"last used {_profile.LastSeen:d MMM yyyy}";
    public Brush StatusColor => DesktopMap.Frozen(Active ? "#FF6FF2" : "#CFC6EA");
    public string Detail => _profile.Setup.Describe() + (_profile.Last is { } l ? $"  ·  {l.Icons.Count} icons remembered, {_profile.History.Count} earlier layouts" : "  ·  nothing remembered yet");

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
