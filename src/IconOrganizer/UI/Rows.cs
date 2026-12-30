using System.Windows;
using System.Windows.Media;
using IconOrganizer.Core;
using Trigger = IconOrganizer.Core.Trigger;

namespace IconOrganizer.UI;

// What the lists in the main window show. Two-way properties call back when the user picks something else.

sealed record PresetRow(Preset Preset, string Name, string Detail, string When);

sealed record Place(string Name, string? ScreenId, bool Skip, bool OwnArea = false, bool Hide = false);

sealed class GroupRow(CategoryPref pref, Category category, int count, List<Place> places, Action<GroupRow> changed)
{
    readonly List<Place> _places = pref.Area is null ? places : [new("Own area", null, false, true), .. places];
    Place _place = pref.Hidden && places.FirstOrDefault(p => p.Hide) is { } hidden ? hidden : pref.Area is not null && !pref.Skip ? new("Own area", null, false, true)
        : places.FirstOrDefault(p => !p.Hide && p.Skip == pref.Skip && (pref.Skip || p.ScreenId == pref.ScreenId)) ?? places[0];
    public CategoryPref Pref => pref;
    public string Name => category.Name;
    public Brush Color { get; } = DesktopMap.Frozen(category.Color);
    public int Count => count;
    public List<Place> Places => _places;
    public Place Place
    {
        get => _place;
        set
        {
            if (value is null || value == _place) return;
            _place = value;
            if (!value.OwnArea) (pref.ScreenId, pref.Area) = (value.ScreenId, null);
            (pref.Skip, pref.Hidden) = (value.Skip, value.Hide);
            changed(this);
        }
    }
}

sealed record CategoryChoice(string Name, string? Id);

sealed class IconRow(DesktopIcon icon, Classification kind, ImageSource? image, bool pinned, List<CategoryChoice> choices, Action<string, string?> changed)
{
    public string Key => icon.Key;
    public double PinOpacity => pinned ? 1 : 0.3;
    public string PinHint => pinned ? "Pinned: sorting and presets leave it where it is. Click to let it go." : "Pin it where it is, so sorting and presets don't move it";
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
    public Brush StatusColor => (Brush)Application.Current.FindResource(Active ? "Teal" : "Soft");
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

sealed record AppChoice(string Name, string App);

sealed record DayChoice(string Name, DayOfWeek[] Days);

sealed record ActionChoice(string Name, string? PresetId);

/// <summary>A trigger on the Automatic page.</summary>
sealed class TriggerRow(Trigger trigger, List<AppChoice> apps, List<ActionChoice> actions, Action changed, Action<Trigger> browse)
{
    static Visibility If(bool on) => on ? Visibility.Visible : Visibility.Collapsed;
    public Trigger Trigger => trigger;
    public Visibility AppVisible => If(trigger.Kind is TriggerKind.AppStarts or TriggerKind.Network);
    public int WhenSpan => trigger.Kind is TriggerKind.AppStarts or TriggerKind.Network or TriggerKind.Time ? 1 : 2;
    public Visibility PutBackVisible => If(trigger.Kind != TriggerKind.Time);
    public string PutBackText => trigger.Kind == TriggerKind.AppStarts ? "Put the icons back when it closes" : "Put the icons back afterwards";
    public Visibility TimeVisible => If(trigger.Kind == TriggerKind.Time);
    public string When => trigger.Kind switch { TriggerKind.Time => "At this time", TriggerKind.AppStarts => "When this opens", TriggerKind.Network => "On this network",
        TriggerKind.Gamepad => "When a game controller is connected", TriggerKind.Battery => "When this PC runs on battery", _ => "When a game goes fullscreen" };
    public List<AppChoice> Apps => apps;
    public List<ActionChoice> Actions => actions;

    public AppChoice? App
    {
        get => apps.FirstOrDefault(a => a.App.Equals(trigger.App, StringComparison.OrdinalIgnoreCase));
        set
        {
            if (value is null || value.App == trigger.App) return;
            if (value.App.Length == 0) { browse(trigger); return; }
            trigger.App = value.App;
            changed();
        }
    }

    public string Time
    {
        get => trigger.Time.ToString("HH:mm");
        set
        {
            if (!TimeOnly.TryParse(value, out var time) || time == trigger.Time) return;
            trigger.Time = time;
            changed();
        }
    }

    static readonly DayOfWeek[] Weekend = [DayOfWeek.Saturday, DayOfWeek.Sunday];
    static readonly DayOfWeek[] Week = [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday];
    public static List<DayChoice> DayChoices { get; } = [new("every day", []), new("on weekdays", Week), new("at weekends", Weekend),
        .. Week.Concat(Weekend).Select(d => new DayChoice($"on {System.Globalization.CultureInfo.CurrentUICulture.DateTimeFormat.GetDayName(d)}", [d]))];
    public List<DayChoice> AllDays => DayChoices;

    public DayChoice Days
    {
        get => DayChoices.FirstOrDefault(d => d.Days.ToHashSet().SetEquals(trigger.Days)) ?? DayChoices[0];
        set
        {
            if (value is null) return;
            trigger.Days = [.. value.Days];
            changed();
        }
    }

    public ActionChoice Action
    {
        get => actions.FirstOrDefault(a => a.PresetId == trigger.PresetId) ?? actions[0];
        set
        {
            if (value is null || value.PresetId == trigger.PresetId) return;
            trigger.PresetId = value.PresetId;
            changed();
        }
    }

    public bool PutBack
    {
        get => trigger.PutBack;
        set { trigger.PutBack = value; changed(); }
    }
}

/// <summary>A shortcut on the Clean up page.</summary>
sealed class ClutterRow(ClutterItem item, ImageSource? image)
{
    public ClutterItem Item => item;
    public string Name => item.Name;
    public string Reason => item.Reason;
    public ImageSource? Image => image;
    /// <summary>Broken shortcuts are ticked to begin with. Which of several duplicates should go is up to the user.</summary>
    public bool Remove { get; set; } = item.Group == 0;
}

sealed record HotkeyRow(string Action, string Name, string Gesture);

sealed record PartChoice(string Name, Part? Part);

public enum WallpaperAction { Leave, Current, Choose, Drop }
sealed record WallpaperChoice(string Name, WallpaperAction Action);

/// <summary>A group on the Boxes page.</summary>
sealed class BoxRow(Category category, BoxStyle style, Action changed)
{
    public string Name => category.Name;
    public Brush Color { get; } = DesktopMap.Frozen(category.Color);
    public bool Show
    {
        get => !style.Hidden.Contains(category.Id);
        set
        {
            style.Hidden.Remove(category.Id);
            if (!value) style.Hidden.Add(category.Id);
            changed();
        }
    }
}

sealed record RuleKindChoice(string Name, RuleKind Kind, string Example);

/// <summary>A rule of one of the user's own groups.</summary>
sealed class RuleRow(GroupRule rule, Action changed, Action kindChanged)
{
    static readonly List<RuleKindChoice> All =
    [
        new("Name has", RuleKind.Name, "Part of the icon's name, such as Unity. Put commas between several."),
        new("Is in folder", RuleKind.Folder, @"Where the program is, such as D:\Emulators. Folders inside it count too."),
        new("Made by", RuleKind.Publisher, "The company in the program's details, such as Adobe."),
        new("File type", RuleKind.FileType, "The ending of a file's name, such as pdf, docx."),
        new("Web address has", RuleKind.Address, "Part of a web link, such as youtube.com."),
    ];
    public GroupRule Rule => rule;
    public List<RuleKindChoice> Kinds => All;
    public string Example => Kind.Example;
    public Visibility FolderVisible => rule.Kind == RuleKind.Folder ? Visibility.Visible : Visibility.Collapsed;
    public RuleKindChoice Kind
    {
        get => All.First(k => k.Kind == rule.Kind);
        set
        {
            if (value is null || value.Kind == rule.Kind) return;
            rule.Kind = value.Kind;
            kindChanged();
        }
    }
    public string Text
    {
        get => rule.Text;
        set
        {
            if (value == rule.Text) return;
            rule.Text = value;
            changed();
        }
    }
}

sealed record GroupIconRow(string Name, string Reason, ImageSource? Image);

/// <summary>One of the user's own theme colours.</summary>
sealed class ColorRow(string key, string name, string color, Action<string, string> changed)
{
    public string Key => key;
    public string Name => name;
    public Brush Brush => DesktopMap.Frozen(color);
    public string Color
    {
        get => color;
        set
        {
            var text = value.Trim();
            if (!text.StartsWith('#')) text = "#" + text;
            if (Themes.TryParse(text, out _) && !text.Equals(color, StringComparison.OrdinalIgnoreCase)) changed(key, text.ToUpperInvariant());
        }
    }
}
