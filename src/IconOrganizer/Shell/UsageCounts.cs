using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using IconOrganizer.Core;
using Microsoft.Win32;

namespace IconOrganizer.Shell;

/// <summary>How often programs and shortcuts were opened, as Windows counts it for this user. Only read, never sent anywhere.</summary>
public static partial class UsageCounts
{
    public static Dictionary<string, Usage> Read()
    {
        var result = new Dictionary<string, Usage>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var root = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\UserAssist");
            foreach (var name in root?.GetSubKeyNames() ?? [])
            {
                using var counts = root!.OpenSubKey(name + @"\Count");
                foreach (var value in counts?.GetValueNames() ?? [])
                {
                    if (counts!.GetValue(value) is not byte[] { Length: >= 8 } data) continue;
                    var path = Expand(Rot13(value));
                    var uses = BitConverter.ToInt32(data, 4);
                    var time = data.Length >= 68 ? BitConverter.ToInt64(data, 60) : 0;
                    var last = time > 0 && time < DateTime.MaxValue.ToFileTimeUtc() ? DateTime.FromFileTimeUtc(time) : default;
                    if (uses <= 0 && last == default) continue;
                    result[path] = result.GetValueOrDefault(path).And(new(uses, last));
                }
            }

            // Newer versions of Windows leave the count above at zero, but still count switches on the taskbar.
            using var switches = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\FeatureUsage\AppSwitched");
            foreach (var value in switches?.GetValueNames() ?? [])
            {
                if (switches!.GetValue(value) is not int count || count <= 0) continue;
                var path = Expand(value);
                var known = result.GetValueOrDefault(path);
                result[path] = known with { Count = known.Count + count };
            }

            // Opening a Start menu or taskbar shortcut is recorded for that shortcut, not for its program.
            foreach (var (file, usage) in result.Where(r => r.Key.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) && r.Key.Contains(":\\")).ToList())
            {
                if (Follow(file) is not { Length: > 0 } start) continue;
                result[start] = result.GetValueOrDefault(start).And(usage);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
        return result;
    }

    static string? Follow(string shortcut)
    {
        try
        {
            if (!File.Exists(shortcut)) return null;
            var (target, arguments, _) = AppInspector.ReadShortcut(shortcut);
            return target.Length == 0 ? null : Usage.Start(target, arguments);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or COMException or ArgumentException) { return null; }
    }

    internal static string Rot13(string s) => string.Concat(s.Select(c =>
        c is >= 'a' and <= 'z' ? (char)('a' + (c - 'a' + 13) % 26) : c is >= 'A' and <= 'Z' ? (char)('A' + (c - 'A' + 13) % 26) : c));

    /// <summary>Paths start with the id of a known folder, such as {6D80...}\Steam\steam.exe for Program Files.</summary>
    static string Expand(string path)
    {
        if (KnownFolder().Match(path) is not { Success: true } m || SHGetKnownFolderPath(Guid.Parse(m.Value), 0, 0, out var p) != 0) return path;
        var folder = Marshal.PtrToStringUni(p);
        Marshal.FreeCoTaskMem(p);
        return folder + path[m.Length..];
    }

    [GeneratedRegex(@"^\{[0-9A-Fa-f-]{36}\}")] private static partial Regex KnownFolder();
    [DllImport("shell32.dll")] static extern int SHGetKnownFolderPath(in Guid id, uint flags, nint token, out nint path);
}
