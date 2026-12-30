using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace IconOrganizer.Shell;

/// <summary>How often programs and shortcuts were opened, as Windows counts it for this user. Only read, never sent anywhere.</summary>
public static partial class UsageCounts
{
    public static Dictionary<string, int> Read()
    {
        var result = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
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
                    if (uses > 0) result[path] = Math.Max(uses, result.GetValueOrDefault(path));
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
        return result;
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
