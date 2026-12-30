using System.Windows;
using System.Windows.Media;

namespace IconOrganizer.UI;

public enum Backdrop { Stars, Curtain, Stripes, Dots, Grid }

/// <summary>A set of colours. The keys are the brush names used in Theme.xaml.</summary>
public sealed record Theme(string Id, string Name, Backdrop Backdrop, string[] Sky, string[] Marks, string[] Logo, Dictionary<string, string> Colors);

/// <summary>The site's own look, and the looks of its shrine pages.</summary>
public static class Themes
{
    /// <summary>What most dark themes share. Edge is the light rim of buttons, Field the inside of text boxes.</summary>
    static Dictionary<string, string> Make(string panel, string hover, string ink, string text, string soft, string second, string frame, string accent,
        string accentText, string face, string shade, string buttonText, string bar, string barText, params (string Key, string Color)[] more)
    {
        var colors = new Dictionary<string, string>
        {
            ["Panel"] = panel, ["PanelHover"] = hover, ["Ink"] = ink, ["Gold"] = text, ["Soft"] = soft, ["Teal"] = second, ["Frame"] = frame,
            ["Pink"] = accent, ["AccentText"] = accentText, ["ButtonFace"] = face, ["ButtonShade"] = shade, ["ButtonText"] = buttonText, ["ButtonOff"] = soft,
            ["Bar"] = bar, ["BarText"] = barText, ["Title"] = panel, ["TitleHover"] = hover, ["TitleText"] = text,
            ["Indigo"] = shade, ["LogoShade"] = shade, ["LogoEdge"] = "#FFFFFF", ["Strong"] = "#FFFFFF", ["Edge"] = "#FFFFFF",
            ["Field"] = "#000000", ["Shadow"] = "#000000", ["MapBack"] = ink,
        };
        foreach (var (key, color) in more) colors[key] = color;
        return colors;
    }

    public static readonly IReadOnlyList<Theme> All =
    [
        new("", "Night sky", Backdrop.Stars, ["#0D0820", "#1D1240", "#2B1B4F"], ["#FFFFFF", "#F7C948", "#6DE0F6", "#FFFFFF", "#FF6FF2"],
            ["#FFC9EE", "#FF9BDD", "#FF5FC4", "#B48CFF"],
            Make("#2B1B4F", "#3C2E7B", "#1B1B2F", "#F7C948", "#CFC6EA", "#6DE0F6", "#F7C948", "#FF6FF2", "#1B1030", "#F7E1FA", "#8059D9", "#1B1030",
                "#FF6FF2", "#1B1030", ("Indigo", "#4932C9"), ("LogoShade", "#4932C9"), ("ButtonOff", "#9A8FB5"), ("MapBack", "#0D0820"))),

        new("velvet", "Velvet Room", Backdrop.Curtain, ["#070B2E", "#0E1650", "#070B2E"], ["#15206A", "#04061C"], ["#FFFFFF", "#F2E3B3", "#C9A85A"],
            Make("#0E1650", "#22307F", "#0A0F38", "#E4E8FF", "#9AA6D8", "#F2E3B3", "#C9A85A", "#C9A85A", "#0A0F38", "#DDE3FF", "#2C3D9A", "#0A0F38",
                "#04061C", "#F2E3B3", ("LogoShade", "#04061C"), ("LogoEdge", "#C9A85A"), ("Title", "#15206A"), ("TitleText", "#F2E3B3"), ("Edge", "#F2E3B3"), ("Field", "#04061C"))),

        new("persona3", "Persona 3", Backdrop.Stars, ["#030817", "#081430", "#0C2A55"], ["#2FB0F0", "#D8ECFF", "#1E4F8C", "#FFFFFF", "#2FB0F0"], ["#FFFFFF", "#D8ECFF", "#2FB0F0"],
            Make("#081430", "#12305F", "#050D22", "#D8ECFF", "#7F9CC2", "#2FB0F0", "#1E6FB8", "#2FB0F0", "#030817", "#D8ECFF", "#1E4F8C", "#030817",
                "#01040C", "#D8ECFF", ("LogoEdge", "#0C1D44"), ("LogoShade", "#1E4F8C"), ("Edge", "#2FB0F0"), ("Field", "#01040C"))),

        new("persona4", "Persona 4", Backdrop.Stripes, ["#FFD400", "#FFD400"], ["#0B0B0B", "#F0B800"], ["#FFE74A", "#FFD400"],
            Make("#141414", "#2C2A14", "#0B0B0B", "#F5F0D8", "#B8B08A", "#FFE74A", "#FFD400", "#FFD400", "#0B0B0B", "#FFF6C2", "#A88C00", "#0B0B0B",
                "#000000", "#FFD400", ("LogoEdge", "#0B0B0B"), ("LogoShade", "#0B0B0B"), ("TitleText", "#FFD400"), ("Edge", "#FFD400"))),

        new("persona5", "Persona 5", Backdrop.Dots, ["#D2000F", "#D2000F"], ["#A8000C"], ["#FFFFFF", "#FFFFFF"],
            Make("#0C0C0C", "#3A0A0E", "#1A1A1A", "#F4F4F4", "#BDBDBD", "#FF5A66", "#FFFFFF", "#E60012", "#FFFFFF", "#F4F4F4", "#7A000A", "#0C0C0C",
                "#000000", "#FFFFFF", ("LogoEdge", "#0C0C0C"), ("LogoShade", "#0C0C0C"), ("MapBack", "#000000"))),

        new("nier", "NieR", Backdrop.Grid, ["#D6D0B7", "#C8C3AB"], ["#BBB59C"], ["#4E4B42", "#4E4B42"],
            Make("#DAD4BB", "#C5BFA5", "#CFC9B0", "#4E4B42", "#6F6B5C", "#7A5A3A", "#8A8570", "#4E4B42", "#DAD4BB", "#E4DFCA", "#A9A38D", "#4E4B42",
                "#4E4B42", "#DAD4BB", ("LogoEdge", "#DAD4BB"), ("LogoShade", "#A9A38D"), ("Title", "#4E4B42"), ("TitleHover", "#6F6B5C"), ("TitleText", "#DAD4BB"),
                ("Strong", "#2F2D27"), ("Edge", "#F1ECD8"), ("Field", "#E4DFCA"), ("Shadow", "#A9A38D"), ("MapBack", "#B4AE95"), ("ButtonOff", "#BDB79F"))),
    ];

    public static Theme Current { get; private set; } = All[0];
    public static event Action? Changed;

    public const string MyId = "custom";
    /// <summary>What can be picked for the user's own theme, and what it colours.</summary>
    public static readonly IReadOnlyList<(string Key, string Name)> MyParts =
        [("Back", "Background"), ("Panel", "Windows"), ("Frame", "Frames"), ("Text", "Text"), ("Second", "Small text"), ("Accent", "Highlights"), ("Button", "Buttons")];
    public static Theme Mine { get; private set; } = BuildMine(new Dictionary<string, string>());

    public static Theme Get(string id) => id == MyId ? Mine : All.FirstOrDefault(t => t.Id == id) ?? All[0];

    /// <summary>The theme for a time of day.</summary>
    public static string IdAt(Core.AppData data, TimeOnly now) => data.NightTheme is { } night && now.IsBetween(data.NightFrom, data.NightTo) ? night : data.Theme;

    /// <summary>The colours of a theme in the parts the user can pick, to start from.</summary>
    public static Dictionary<string, string> PartsOf(Theme t) => new()
    {
        ["Back"] = t.Sky[^1], ["Panel"] = t.Colors["Panel"], ["Frame"] = t.Colors["Frame"], ["Text"] = t.Colors["Gold"],
        ["Second"] = t.Colors["Teal"], ["Accent"] = t.Colors["Pink"], ["Button"] = t.Colors["ButtonFace"],
    };

    /// <summary>Makes a whole theme from the few colours the user picked. The rest is mixed so that text stays readable.</summary>
    public static Theme BuildMine(IReadOnlyDictionary<string, string> picked)
    {
        var parts = PartsOf(All[0]);
        foreach (var (key, color) in picked) if (parts.ContainsKey(key) && TryParse(color, out _)) parts[key] = color;
        string back = parts["Back"], panel = parts["Panel"], text = parts["Text"], accent = parts["Accent"], button = parts["Button"];
        var dark = Light(panel) < 0.5;
        string ink = Mix(panel, dark ? "#000000" : "#FFFFFF", 0.35), shade = Mix(accent, "#000000", 0.45);
        var on = Contrast(accent);
        return new(MyId, "My colours", Backdrop.Stars, [Mix(back, "#000000", dark ? 0.5 : 0.1), back], [text, accent, parts["Second"], text, parts["Frame"]], [Mix(accent, "#FFFFFF", 0.6), accent],
            Make(panel, Mix(panel, text, 0.15), ink, text, Mix(text, panel, 0.3), parts["Second"], parts["Frame"], accent, on, button, shade, Contrast(button), accent, on,
                ("LogoEdge", dark ? "#FFFFFF" : "#1B1B1B"), ("Strong", Contrast(ink)), ("Field", Mix(panel, dark ? "#000000" : "#FFFFFF", 0.65)),
                ("Shadow", Mix(back, "#000000", 0.6)), ("ButtonOff", Mix(button, panel, 0.45)), ("MapBack", Mix(panel, dark ? "#000000" : "#FFFFFF", 0.5))));
    }

    static double Light(string color) => Parse(color) is var c ? (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255 : 0;
    static string Contrast(string color) => Light(color) > 0.5 ? "#141414" : "#FFFFFF";

    public static string Mix(string a, string b, double share)
    {
        Color x = Parse(a), y = Parse(b);
        byte M(byte p, byte q) => (byte)Math.Round(p + (q - p) * share);
        return $"#{M(x.R, y.R):X2}{M(x.G, y.G):X2}{M(x.B, y.B):X2}";
    }

    public static bool TryParse(string color, out Color result)
    {
        result = default;
        if (color.Length != 7 || color[0] != '#' || !uint.TryParse(color.AsSpan(1), System.Globalization.NumberStyles.AllowHexSpecifier, null, out _)) return false;
        result = Parse(color);
        return true;
    }

    /// <summary>Uses the user's own colours from now on.</summary>
    public static void SetMine(IReadOnlyDictionary<string, string> picked)
    {
        Mine = BuildMine(picked);
        if (Current.Id == MyId) Apply(MyId);
    }

    /// <summary>Colours everything. Must have been called once before a window is made.</summary>
    public static void Apply(string id)
    {
        Current = Get(id);
        var resources = Application.Current.Resources;
        foreach (var (key, color) in Current.Colors) resources[key] = DesktopMap.Frozen(color);
        var logo = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(0, 1) };
        for (var i = 0; i < Current.Logo.Length; i++)
            logo.GradientStops.Add(new(Parse(Current.Logo[i]), 0.1 + 0.85 * i / (Current.Logo.Length - 1)));
        logo.Freeze();
        resources["LogoFill"] = logo;
        Changed?.Invoke();
    }

    public static Color Parse(string color) => (Color)ColorConverter.ConvertFromString(color);
}
