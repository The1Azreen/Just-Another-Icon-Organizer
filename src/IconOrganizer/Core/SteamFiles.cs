using System.Buffers.Binary;
using System.Text;
using System.Text.RegularExpressions;

namespace IconOrganizer.Core;

/// <summary>One level of Steam's settings format: names with a text, a number or another level.</summary>
public sealed class VdfNode : Dictionary<string, object>
{
    public VdfNode() : base(StringComparer.OrdinalIgnoreCase) { }
    public VdfNode? Node(string key) => this.GetValueOrDefault(key) as VdfNode;
    public string Text(string key) => this.GetValueOrDefault(key)?.ToString() ?? "";
    public long Number(string key) => long.TryParse(Text(key), out var n) ? n : 0;
}

/// <summary>Reads the files in which Steam keeps what it knows about games. Nothing here touches the disk.</summary>
public static partial class SteamFiles
{
    const uint AppsSplit = 0x0756442A, AppsWithKeyTable = 0x07564429, AppsWithTwoHashes = 0x07564428, AppsOldest = 0x07564427;
    const uint Packages = 0x06565528, PackagesOld = 0x06565527;

    /// <summary>The apps in one of Steam's "appinfo" files. Newer versions of Steam have 256 small ones, older ones a single file.</summary>
    public static List<VdfNode> ReadApps(byte[] file)
    {
        var result = new List<VdfNode>();
        var version = U32(file, 0);
        if (version == AppsSplit)
        {
            // Header, index, key names, data. The data can be read from start to end, so the index isn't needed.
            const int header = 44;
            int index = (int)U32(file, 20), names = (int)U32(file, 28), at = header + index + names;
            var keys = Names(file.AsSpan(header + index, names), (int)U32(file, 24));
            while (at < file.Length)
            {
                at += 20;  // a hash
                if (Level(file, ref at, keys).Node("appinfo") is { } app) result.Add(app);
            }
        }
        else if (version is AppsWithKeyTable or AppsWithTwoHashes or AppsOldest)
        {
            var at = 8;
            List<string>? keys = null;
            if (version == AppsWithKeyTable)
            {
                var table = (int)BinaryPrimitives.ReadInt64LittleEndian(file.AsSpan(8));
                keys = Names(file.AsSpan(table + 4), (int)U32(file, table));
                at = 16;
            }
            while (U32(file, at) != 0)
            {
                var next = at + 8 + (int)U32(file, at + 4);
                at += 8 + (version == AppsOldest ? 40 : 60);
                if (Level(file, ref at, keys).Node("appinfo") is { } app) result.Add(app);
                at = next;
            }
        }
        else throw new InvalidDataException("Steam keeps its list of games in a way this app doesn't know yet");
        return result;
    }

    /// <summary>The apps in the licences of this account. Package 0 is what everyone has, such as dedicated servers.</summary>
    public static HashSet<uint> ReadOwned(byte[] file)
    {
        var version = U32(file, 0);
        if (version is not (Packages or PackagesOld)) throw new InvalidDataException("Steam keeps its licences in a way this app doesn't know yet");
        var owned = new HashSet<uint>();
        for (var at = 8; U32(file, at) is var id && id != uint.MaxValue;)
        {
            at += version == Packages ? 36 : 28;
            var package = Level(file, ref at, null);
            if (id == 0) continue;
            foreach (var app in package.Values.OfType<VdfNode>().Select(p => p.Node("appids")).OfType<VdfNode>().SelectMany(a => a.Values)) owned.Add(unchecked((uint)(int)app));
        }
        return owned;
    }

    static uint U32(byte[] file, int at) => BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(at));

    static List<string> Names(ReadOnlySpan<byte> bytes, int count)
    {
        var names = new List<string>(count);
        while (names.Count < count)
        {
            var end = bytes.IndexOf((byte)0);
            names.Add(Encoding.UTF8.GetString(bytes[..end]));
            bytes = bytes[(end + 1)..];
        }
        return names;
    }

    static string Text(byte[] file, ref int at)
    {
        var length = file.AsSpan(at).IndexOf((byte)0);
        if (length < 0) throw new InvalidDataException("A file of Steam's ends too soon");
        var text = Encoding.UTF8.GetString(file, at, length);
        at += length + 1;
        return text;
    }

    static VdfNode Level(byte[] file, ref int at, List<string>? keys, int depth = 0)
    {
        if (depth > 64) throw new InvalidDataException("A file of Steam's can't be read");
        var node = new VdfNode();
        while (file[at++] is var kind && kind != 8)
        {
            string key;
            if (keys is null) key = Text(file, ref at);
            else { key = keys[(int)U32(file, at)]; at += 4; }
            switch (kind)
            {
                case 0: node[key] = Level(file, ref at, keys, depth + 1); break;
                case 1: node[key] = Text(file, ref at); break;
                case 2: node[key] = (int)U32(file, at); at += 4; break;
                case 7: node[key] = BinaryPrimitives.ReadUInt64LittleEndian(file.AsSpan(at)); at += 8; break;
                default: throw new InvalidDataException("A file of Steam's can't be read");
            }
        }
        return node;
    }

    /// <summary>Reads the same format written as text, such as "libraryfolders.vdf".</summary>
    public static VdfNode ReadText(string text)
    {
        var root = new VdfNode();
        var open = new Stack<VdfNode>([root]);
        string? key = null;
        foreach (Match token in Token().Matches(text).Where(t => t.Value[0] != '/'))
        {
            if (token.Value == "{")
            {
                var inner = new VdfNode();
                open.Peek()[key ?? ""] = inner;
                open.Push(inner);
                key = null;
            }
            else if (token.Value == "}") { if (open.Count > 1) open.Pop(); key = null; }
            else
            {
                var word = token.Groups[1].Value.Replace("\\\\", "\\").Replace("\\\"", "\"");
                if (key is null) key = word;
                else { open.Peek()[key] = word; key = null; }
            }
        }
        return root;
    }

    [GeneratedRegex("""\{|\}|"((?:[^"\\]|\\.)*)"|//[^\n]*""")] private static partial Regex Token();
}
