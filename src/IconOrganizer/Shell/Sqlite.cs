using System.Runtime.InteropServices;
using System.Text;

namespace IconOrganizer.Shell;

/// <summary>Reads a database of another program with the SQLite that comes with Windows. It can't write.</summary>
sealed class Sqlite : IDisposable
{
    const int Row = 100, Done = 101, ReadOnly = 1, Uri = 0x40;
    nint _db;

    public Sqlite(string file)
    {
        var uri = "file:///" + string.Join('/', file.Replace('\\', '/').Split('/').Select((p, i) => i == 0 ? p : System.Uri.EscapeDataString(p)));
        try { Open(uri + "?mode=ro"); }
        // While its program is closed, a database can lack the helper files it is normally read with.
        catch (IOException) { Open(uri + "?mode=ro&immutable=1"); }
    }

    void Open(string uri)
    {
        var failed = sqlite3_open_v2(Bytes(uri), out _db, ReadOnly | Uri, 0) != 0;
        if (!failed)
        {
            sqlite3_busy_timeout(_db, 2000);
            try { Query("select count(*) from sqlite_master"); return; }
            catch (IOException) { }
        }
        Dispose();
        throw new IOException("The list of games can't be read now");
    }

    public List<string?[]> Query(string sql)
    {
        if (sqlite3_prepare_v2(_db, Bytes(sql), -1, out var statement, 0) != 0) throw new IOException(Text(sqlite3_errmsg(_db)));
        try
        {
            var rows = new List<string?[]>();
            int step;
            while ((step = sqlite3_step(statement)) == Row)
            {
                var row = new string?[sqlite3_column_count(statement)];
                for (var i = 0; i < row.Length; i++) row[i] = Text(sqlite3_column_text(statement, i));
                rows.Add(row);
            }
            return step == Done ? rows : throw new IOException(Text(sqlite3_errmsg(_db)));
        }
        finally { sqlite3_finalize(statement); }
    }

    static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text + '\0');
    static string? Text(nint text) => Marshal.PtrToStringUTF8(text);

    public void Dispose()
    {
        if (_db != 0) sqlite3_close_v2(_db);
        _db = 0;
    }

    const string Dll = "winsqlite3.dll";
    [DllImport(Dll)] static extern int sqlite3_open_v2(byte[] file, out nint db, int flags, nint vfs);
    [DllImport(Dll)] static extern int sqlite3_busy_timeout(nint db, int milliseconds);
    [DllImport(Dll)] static extern int sqlite3_prepare_v2(nint db, byte[] sql, int length, out nint statement, nint tail);
    [DllImport(Dll)] static extern int sqlite3_step(nint statement);
    [DllImport(Dll)] static extern int sqlite3_column_count(nint statement);
    [DllImport(Dll)] static extern nint sqlite3_column_text(nint statement, int column);
    [DllImport(Dll)] static extern int sqlite3_finalize(nint statement);
    [DllImport(Dll)] static extern nint sqlite3_errmsg(nint db);
    [DllImport(Dll)] static extern int sqlite3_close_v2(nint db);
}
