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

    public static Theme Get(string id) => All.FirstOrDefault(t => t.Id == id) ?? All[0];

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
