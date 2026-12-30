using System.Runtime.InteropServices;

namespace IconOrganizer.Shell;

// COM interfaces for Explorer's desktop view. Methods we never call are kept as placeholders because
// their order defines the vtable: do not reorder or remove any.

[StructLayout(LayoutKind.Sequential)]
struct POINT { public int X, Y; }

[ComImport, Guid("9BA05972-F6A8-11CF-A442-00A0C90A8F39")]
class ShellWindows;

[ComImport, Guid("85CB6900-4D95-11CF-960C-0080C7F4EE85"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
interface IShellWindows
{
    int Count { get; }
    [return: MarshalAs(UnmanagedType.IDispatch)] object Item(object index);
    [return: MarshalAs(UnmanagedType.IUnknown)] object NewEnum();
    void Register([MarshalAs(UnmanagedType.IDispatch)] object pid, int hwnd, int swClass, out int cookie);
    void RegisterPending(int threadId, ref object loc, ref object locRoot, int swClass, out int cookie);
    void Revoke(int cookie);
    void OnNavigate(int cookie, ref object loc);
    void OnActivated(int cookie, bool active);
    [return: MarshalAs(UnmanagedType.IDispatch)]
    object FindWindowSW(ref object loc, ref object locRoot, int swClass, out int hwnd, int options);
}

[ComImport, Guid("6D5140C1-7436-11CE-8034-00AA006009FA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IServiceProvider
{
    [return: MarshalAs(UnmanagedType.IUnknown)]
    object QueryService(in Guid service, in Guid iid);
}

[ComImport, Guid("000214E2-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IShellBrowser
{
    nint GetWindow();
    void ContextSensitiveHelp(bool enter);
    void InsertMenusSB(nint menu, nint widths);
    void SetMenuSB(nint menu, nint oleMenu, nint hwnd);
    void RemoveMenusSB(nint menu);
    void SetStatusTextSB(nint text);
    void EnableModelessSB(bool enable);
    void TranslateAcceleratorSB(nint msg, ushort id);
    void BrowseObject(nint pidl, uint flags);
    void GetViewStateStream(uint mode, out nint stream);
    void GetControlWindow(uint id, out nint hwnd);
    void SendControlMsg(uint id, uint msg, nint w, nint l, out nint result);
    [return: MarshalAs(UnmanagedType.IUnknown)] object QueryActiveShellView();
}

// Only the first method is needed. IOleWindow itself can't be asked for: Explorer doesn't marshal it.
[ComImport, Guid("000214E3-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IShellView
{
    nint GetWindow();
}

[ComImport, Guid("1AF3A467-214F-4298-908E-06B03E0B39F9"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IFolderView2
{
    // IFolderView
    uint GetCurrentViewMode();
    void SetCurrentViewMode(uint mode);
    void GetFolder(in Guid iid, out nint folder);
    nint Item(int index);
    int ItemCount(uint flags);
    void Items(uint flags, in Guid iid, out nint items);
    int GetSelectionMarkedItem();
    int GetFocusedItem();
    POINT GetItemPosition(nint pidl);
    void GetSpacing(ref POINT spacing);
    POINT GetDefaultSpacing();
    [PreserveSig] int GetAutoArrange();
    void SelectItem(int index, uint flags);
    void SelectAndPositionItems(uint count, [MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] nint[] pidls,
        [MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] POINT[] points, uint flags);

    // IFolderView2
    void SetGroupBy(nint key, bool ascending);
    void GetGroupBy(nint key, nint ascending);
    void SetViewProperty(nint pidl, nint key, nint value);
    void GetViewProperty(nint pidl, nint key, nint value);
    void SetTileViewProperties(nint pidl, nint list);
    void SetExtendedTileViewProperties(nint pidl, nint list);
    void SetText(int type, nint text);
    void SetCurrentFolderFlags(uint mask, uint flags);
    uint GetCurrentFolderFlags();
    int GetSortColumnCount();
    void SetSortColumns(nint columns, int count);
    void GetSortColumns(nint columns, int count);
    void GetItem(int index, in Guid iid, out nint item);
    void GetVisibleItem(int start, bool previous, out int item);
    void GetSelectedItem(int start, out int item);
    void GetSelection(bool noneImpliesFolder, out nint items);
    void GetSelectionState(nint pidl, out uint flags);
    void InvokeVerbOnSelection(nint verb);
    void SetViewModeAndIconSize(int mode, int size);
    void GetViewModeAndIconSize(out int mode, out int size);
}

[ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IShellItem
{
    void BindToHandler(nint context, in Guid handler, in Guid iid, out nint result);
    void GetParent(out nint parent);
    [PreserveSig] int GetDisplayName(uint form, out nint name);
}

[ComImport, Guid("BCC18B79-BA16-442F-80C4-8A59C30C463B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IShellItemImageFactory
{
    [PreserveSig] int GetImage(SIZE size, int flags, out nint bitmap);
}

[StructLayout(LayoutKind.Sequential)]
struct SIZE { public int W, H; }

[ComImport, Guid("00021401-0000-0000-C000-000000000046")]
class ShellLink;

[ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IShellLinkW
{
    [PreserveSig] int GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder path, int max, nint findData, uint flags);
    void GetIDList(out nint pidl);
    void SetIDList(nint pidl);
    [PreserveSig] int GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder text, int max);
    void SetDescription(nint text);
    void GetWorkingDirectory(nint text, int max);
    void SetWorkingDirectory(nint text);
    [PreserveSig] int GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder text, int max);
}

[ComImport, Guid("0000010B-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IPersistFile
{
    void GetClassID(out Guid id);
    [PreserveSig] int IsDirty();
    void Load([MarshalAs(UnmanagedType.LPWStr)] string file, uint mode);
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
struct PROPERTYKEY { public Guid Set; public int Id; }

[StructLayout(LayoutKind.Sequential)]
struct PROPVARIANT { public short Type, A, B, C; public nint Pointer, More; }

[ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IPropertyStore
{
    void GetCount(out uint count);
    void GetAt(uint index, out PROPERTYKEY key);
    [PreserveSig] int GetValue(in PROPERTYKEY key, out PROPVARIANT value);
}

static class Native
{
    [DllImport("ole32.dll")] public static extern int PropVariantClear(ref PROPVARIANT value);

    [DllImport("shell32.dll", PreserveSig = false)]
    public static extern void SHGetDesktopFolder(out nint folder);

    [DllImport("shell32.dll")]
    public static extern int SHCreateItemWithParent(nint parentPidl, nint folder, nint pidl, in Guid iid,
        [MarshalAs(UnmanagedType.Interface)] out IShellItem? item);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    public static extern void SHCreateItemFromParsingName(string path, nint context, in Guid iid,
        [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory item);

    [DllImport("shell32.dll")]
    public static extern int SHQueryUserNotificationState(out int state);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern nint FindWindowEx(nint parent, nint after, string? cls, string? title);

    [DllImport("user32.dll")] public static extern bool ClientToScreen(nint hwnd, ref POINT p);
    [DllImport("gdi32.dll")] public static extern bool DeleteObject(nint handle);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern uint RegisterWindowMessage(string name);
}
