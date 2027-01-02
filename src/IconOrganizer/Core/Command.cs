namespace IconOrganizer.Core;

/// <summary>What the command line asks for, such as <c>--apply "Work"</c>.</summary>
public sealed record Command(string Name, string Argument = "")
{
    public const string Help = """
        --apply "name"   apply a preset
        --sort           sort the desktop
        --undo           put the icons back to before the last change
        --unroll         show the icons of rolled up groups and of all pages
        --page "name"    show a page; "next" for the next one, "all" for every icon
        --tab "name"     open the tab of a group; "next" for the next one
        --icons          hide all icons, or show them again
        --launch         open the quick launcher
        --list           list the presets
        --quit           close the app
        --tray           start without a window
        --data "folder"  use another data folder
        """;

    /// <summary>The command in the arguments, or null when there is none. Throws <see cref="ArgumentException"/> for something unknown.</summary>
    public static Command? Parse(string[] args)
    {
        Command? found = null;
        for (var i = 0; i < args.Length; i++)
        {
            string Next() => i + 1 < args.Length ? args[++i] : throw new ArgumentException($"{args[i]} needs a value after it");
            switch (args[i].ToLowerInvariant())
            {
                case "--tray": break;
                case "--data": Next(); break;
                case "--apply": found = new("apply", Next()); break;
                case "--page": found = new("page", Next()); break;
                case "--tab": found = new("tab", Next()); break;
                case "--icons" or "--sort" or "--undo" or "--unroll" or "--launch" or "--list" or "--quit" or "--help": found = new(args[i][2..].ToLowerInvariant()); break;
                case "-h" or "/?": found = new("help"); break;
                default: throw new ArgumentException($"Unknown option {args[i]}");
            }
        }
        return found;
    }

    public string ToLine() => $"{Name} {Argument.ReplaceLineEndings(" ")}";
    public static Command FromLine(string line) => line.Split(' ', 2) is [var name, var argument] ? new(name, argument) : new(line);
}

public sealed partial class Controller
{
    /// <summary>Carries out a command and says how it went.</summary>
    public async Task<(bool Ok, string Text)> RunAsync(Command command)
    {
        var said = "";
        var wrong = false;
        void Hear(string text, bool bad) => (said, wrong) = (text, bad);
        Said += Hear;
        try
        {
            switch (command.Name)
            {
                case "apply":
                    var preset = Data.Presets.FirstOrDefault(p => p.Name.Equals(command.Argument, StringComparison.CurrentCultureIgnoreCase));
                    return preset is null ? (false, $"There is no preset called \"{command.Argument}\"") : (await ApplyPresetAsync(preset), said);
                case "sort": return (await ApplySortAsync(), said);
                case "undo":
                    if (Data.Undo.Count == 0) return (false, "There is nothing to undo");
                    await UndoAsync();
                    return (true, said);
                case "unroll":
                    await UnrollAsync();
                    return (true, "Showed all icons");
                case "page":
                    if (command.Argument.Equals("next", StringComparison.OrdinalIgnoreCase)) await ShowNextPageAsync();
                    else if (Data.Pages.FirstOrDefault(p => p.Name.Equals(command.Argument, StringComparison.CurrentCultureIgnoreCase)) is { } page) await ShowPageAsync(page);
                    else if (command.Argument.Equals("all", StringComparison.OrdinalIgnoreCase)) await ShowPageAsync(null);
                    else return (false, $"There is no page called \"{command.Argument}\"");
                    return (true, said);
                case "tab":
                    if (command.Argument.Equals("next", StringComparison.OrdinalIgnoreCase)) await ShowNextTabAsync();
                    else if (SharedBoxes.SelectMany(t => t.Groups).FirstOrDefault(g => Data.GroupOf(g).Name.Equals(command.Argument, StringComparison.CurrentCultureIgnoreCase)) is { } group) await ShowTabAsync(group);
                    else return (false, $"There is no tab called \"{command.Argument}\"");
                    return (!wrong, said);
                case "icons":
                    await ToggleIconsAsync();
                    return (true, said);
                case "list": return (true, string.Join("\n", Data.Presets.Select(p => p.Name)));
                default: return (false, $"Unknown command {command.Name}");
            }
        }
        finally { Said -= Hear; }
    }
}
