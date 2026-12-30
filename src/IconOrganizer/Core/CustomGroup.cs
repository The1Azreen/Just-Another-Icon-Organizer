namespace IconOrganizer.Core;

public enum RuleKind { Name, Folder, Publisher, FileType, Address }

/// <summary>One reason for an icon to belong to a group of the user's own.</summary>
public sealed class GroupRule
{
    public RuleKind Kind { get; set; }
    /// <summary>What to look for. All kinds but folders take several, with commas between them.</summary>
    public string Text { get; set; } = "";

    /// <summary>The part of the rule that fits an icon, or null when none does.</summary>
    public string? Match(AppInfo app)
    {
        if (Kind == RuleKind.Folder)
        {
            var folder = Environment.ExpandEnvironmentVariables(Text.Trim().Trim('"')).Replace('/', '\\').TrimEnd('\\');
            var path = app.Target.Length > 0 ? app.Target : app.Key;
            return folder.Length > 0 && path.StartsWith(folder + "\\", StringComparison.OrdinalIgnoreCase) ? folder : null;
        }
        return Text.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault(t => Fits(app, t));
    }

    bool Fits(AppInfo app, string text)
    {
        bool In(string where) => where.Contains(text, StringComparison.CurrentCultureIgnoreCase);
        return Kind switch
        {
            RuleKind.Name => In(app.Name),
            RuleKind.Publisher => In(app.Company),
            RuleKind.Address => app.Target.Contains("://") && In(app.Target),
            // A shortcut to a document counts as that kind of document.
            RuleKind.FileType => !app.IsFolder && text.TrimStart('*', '.') is { Length: > 0 } type
                && new[] { app.Key, app.Target }.Any(f => Path.GetExtension(f).TrimStart('.').Equals(type, StringComparison.OrdinalIgnoreCase)),
            _ => false,
        };
    }

    public string Describe(string found) => Kind switch
    {
        RuleKind.Folder => $"is in {found}",
        RuleKind.Publisher => $"made by \"{found}\"",
        RuleKind.FileType => $"{found.TrimStart('*', '.').ToUpperInvariant()} file",
        RuleKind.Address => $"address has \"{found}\"",
        _ => $"name has \"{found}\"",
    };
}

/// <summary>A group the user made. An icon belongs to it when any of its rules fits.</summary>
public sealed class CustomGroup
{
    public string Id { get; set; } = "my-" + Guid.NewGuid().ToString("N")[..12];
    public string Name { get; set; } = "";
    public string Color { get; set; } = "#7CF5B0";
    public List<GroupRule> Rules { get; set; } = [];
    /// <summary>Where tidying up moves loose files of this group; empty for where that kind of file usually goes.</summary>
    public string MoveTo { get; set; } = "";
}
