namespace IconOrganizer.Core;

/// <summary>A window on the desktop that shows what is in a folder.</summary>
public sealed class FolderBox
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Folder { get; set; } = "";
    /// <summary>Empty for the folder's own name.</summary>
    public string Name { get; set; } = "";
    public Area Place { get; set; } = new("", 0, 0, 0, 0);
    public bool RolledUp { get; set; }
    public bool NewestFirst { get; set; }

    [System.Text.Json.Serialization.JsonIgnore]
    public string Title => Name.Length > 0 ? Name : Path.GetFileName(Folder.TrimEnd('\\')) is { Length: > 0 } last ? last : Folder;

    /// <summary>Where it is on the screens, or null while its screen is away.</summary>
    public Box? Bounds(DisplaySetup setup)
    {
        if (setup.Screens.FirstOrDefault(s => s.Id == Place.ScreenId) is not { } screen) return null;
        var work = screen.Work;
        int w = Math.Clamp((int)Math.Round(Place.W * work.W), Math.Min(200, work.W), work.W), h = Math.Clamp((int)Math.Round(Place.H * work.H), Math.Min(120, work.H), work.H);
        return new(work.X + Math.Clamp((int)Math.Round(Place.X * work.W), 0, work.W - w), work.Y + Math.Clamp((int)Math.Round(Place.Y * work.H), 0, work.H - h), w, h);
    }

    public void MoveTo(Box bounds, DisplaySetup setup)
    {
        if (setup.ScreenAt(new(bounds.X + bounds.W / 2, bounds.Y + bounds.H / 2)) is not { } screen) return;
        double w = screen.Work.W, h = screen.Work.H;
        Place = new(screen.Id, (bounds.X - screen.Work.X) / w, (bounds.Y - screen.Work.Y) / h, bounds.W / w, bounds.H / h);
    }
}

public sealed partial class Controller
{
    /// <summary>Parts of the desktop where icons would be covered.</summary>
    List<Box> Covered => Data.Folders.Select(f => f.Bounds(Setup)).OfType<Box>().ToList();

    /// <summary>The same, and the boxes that groups with tabs share.</summary>
    List<Box> CoveredAndTabs
    {
        get
        {
            var board = new Board(Setup, Desktop.Spacing, Desktop.IconSize);
            return [.. Covered, .. TabPlaces().Select(t => TabPlanner.Bounds(t.Place, board.GridOf(t.Place.ScreenId)!))];
        }
    }

    /// <summary>Puts a new box in the middle of the main screen.</summary>
    public FolderBox AddFolder(string folder)
    {
        var step = Data.Folders.Count % 6 * 0.03;
        var box = new FolderBox { Folder = folder, Place = new(Setup.Primary?.Id ?? "", 0.36 + step, 0.3 + step, 0.28, 0.4) };
        Data.Folders.Add(box);
        Save();
        Changed?.Invoke();
        return box;
    }

    public void RemoveFolder(FolderBox box)
    {
        Data.Folders.Remove(box);
        Save();
        Said?.Invoke($"Removed the box for \"{box.Title}\". The folder itself is still there", false);
        Changed?.Invoke();
    }

    /// <summary>An icon that isn't kept, because folders can hold any number of files.</summary>
    public Task<System.Windows.Media.Imaging.BitmapSource?> ReadImageAsync(string path) => _shell.Run(() => Shell.IconImages.Load(path, 48));
}
