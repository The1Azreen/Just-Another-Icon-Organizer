using System.Runtime.InteropServices;
using IconOrganizer.Core;

namespace IconOrganizer.Shell;

/// <summary>The files in the user's desktop folder, and where Windows keeps other things.</summary>
static class DesktopFiles
{
    public static List<FileFacts> Read()
    {
        // Reading a file that is only in the cloud would download it, so those are left out.
        const FileAttributes notHere = (FileAttributes)0x440000, leaveOut = FileAttributes.Hidden | FileAttributes.System | FileAttributes.Offline | notHere;
        var folder = new DirectoryInfo(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
        return folder.Exists ? folder.EnumerateFiles().Where(f => (f.Attributes & leaveOut) == 0)
            .Select(f => new FileFacts(f.FullName, f.LastWriteTime > f.CreationTime ? f.LastWriteTime : f.CreationTime)).ToList() : [];
    }

    public static string FolderOf(Shelf shelf)
    {
        if (shelf != Shelf.Downloads)
            return Environment.GetFolderPath(shelf switch
            {
                Shelf.Pictures => Environment.SpecialFolder.MyPictures, Shelf.Videos => Environment.SpecialFolder.MyVideos,
                Shelf.Music => Environment.SpecialFolder.MyMusic, _ => Environment.SpecialFolder.MyDocuments,
            });
        if (SHGetKnownFolderPath(new("374DE290-123F-4565-9164-39C4925E467B"), 0, 0, out var text) != 0) return "";
        try { return Marshal.PtrToStringUni(text) ?? ""; }
        finally { Marshal.FreeCoTaskMem(text); }
    }

    [DllImport("shell32.dll")] static extern int SHGetKnownFolderPath(in Guid folder, uint flags, nint token, out nint path);
}
