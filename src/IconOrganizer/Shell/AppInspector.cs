using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using IconOrganizer.Core;

namespace IconOrganizer.Shell;

/// <summary>Looks behind a desktop icon: the shortcut's target, who made the program, and signs of a game engine.</summary>
public static class AppInspector
{
    public static AppInfo Inspect(DesktopIcon icon)
    {
        var info = new AppInfo { Key = icon.Key, Name = icon.Name };
        if (icon.Key.StartsWith("::", StringComparison.Ordinal)) return info;
        try
        {
            info = info with { Created = File.GetCreationTimeUtc(icon.Key) };
            if (Directory.Exists(icon.Key)) return info with { IsFolder = true };
            // Never download a cloud-only file just to sort it.
            const FileAttributes cloudOnly = (FileAttributes)0x400000 | FileAttributes.Offline;
            if ((File.GetAttributes(icon.Key) & cloudOnly) != 0) return info;

            switch (Path.GetExtension(icon.Key).ToLowerInvariant())
            {
                case ".url":
                    return info with { Target = UrlOf(icon.Key) };
                case ".lnk":
                    var (target, args) = ReadShortcut(icon.Key);
                    return Describe(info with { Target = target, Arguments = args }, target);
                case ".exe":
                    return Describe(info, icon.Key);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or COMException or ArgumentException or NotSupportedException)
        {
            Trace.WriteLine($"Can't inspect {icon.Key}: {e.Message}");
        }
        return info;
    }

    static AppInfo Describe(AppInfo info, string exe)
    {
        // Network paths can hang for a long time when the server is away.
        if (exe.Length == 0 || exe.StartsWith(@"\\", StringComparison.Ordinal) || !File.Exists(exe)) return info;
        var version = FileVersionInfo.GetVersionInfo(exe);
        return info with
        {
            Company = version.CompanyName ?? "",
            Product = version.ProductName ?? "",
            Description = version.FileDescription ?? "",
            GameEngine = EngineNextTo(exe),
        };
    }

    static string? EngineNextTo(string exe)
    {
        var folder = Path.GetDirectoryName(exe);
        if (folder is null) return null;
        bool Has(string name) => File.Exists(Path.Combine(folder, name));
        // Unity's own editor ships UnityPlayer files too, but never a <name>_Data folder beside its exe.
        if (Has("UnityPlayer.dll") && Directory.Exists(Path.Combine(folder, Path.GetFileNameWithoutExtension(exe) + "_Data"))) return "Unity game files";
        if (Has("steam_api64.dll") || Has("steam_api.dll")) return "Steam game library";
        if (Has("EOSSDK-Win64-Shipping.dll")) return "Epic game library";
        if (Has("data.win")) return "GameMaker game files";
        if (Directory.Exists(Path.Combine(folder, "Engine", "Binaries")) && Directory.EnumerateFiles(folder, "*.exe").Take(4).Count() < 4) return "Unreal game files";
        return null;
    }

    static string UrlOf(string file) =>
        File.ReadLines(file).Take(50).FirstOrDefault(l => l.StartsWith("URL=", StringComparison.OrdinalIgnoreCase))?[4..].Trim() ?? "";

    static (string Target, string Arguments) ReadShortcut(string file)
    {
        var link = (IShellLinkW)new ShellLink();
        try
        {
            ((IPersistFile)link).Load(file, 0);
            var target = new StringBuilder(1024);
            var args = new StringBuilder(2048);
            link.GetPath(target, target.Capacity, 0, 0);
            link.GetArguments(args, args.Capacity);
            return (Environment.ExpandEnvironmentVariables(target.ToString()), args.ToString());
        }
        finally { Marshal.ReleaseComObject(link); }
    }
}
