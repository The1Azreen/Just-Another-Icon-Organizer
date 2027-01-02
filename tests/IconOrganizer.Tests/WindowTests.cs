using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using IconOrganizer.UI;
using Trigger = IconOrganizer.Core.Trigger;
using static IconOrganizer.Tests.TestData;

namespace IconOrganizer.Tests;

public class WindowTests
{
    static void DrawBoxes(Theme theme)
    {
        static Color At(System.Windows.Media.Imaging.BitmapSource picture, int x, int y)
        {
            var p = new byte[4];
            picture.CopyPixels(new Int32Rect(x, y, 1, 1), p, 4, 0);
            return Color.FromArgb(p[3], p[2], p[1], p[0]);
        }
        var games = Category.BuiltIn.First(c => c.Id == "games");
        var frame = BoxArt.Frame(new BoxStyle(), games, 400, 300, 2);
        Assert.Equal((400, 300), (frame.PixelWidth, frame.PixelHeight));
        Assert.Equal(Themes.Parse(theme.Colors["Frame"]), At(frame, 200, 1));
        Assert.Equal(Themes.Parse(theme.Colors["Panel"]), At(frame, 200, 5));
        for (var x = 10; x < 390; x += 7) Assert.InRange(At(frame, x, 150).A, 1, 110);  // the icons under it can be seen
        Assert.Equal(0, At(BoxArt.Frame(new BoxStyle { Fill = 0 }, games, 400, 300, 2), 200, 150).A);
        Assert.Equal(Themes.Parse(games.Color), At(BoxArt.Frame(new BoxStyle { Look = BoxLook.Plain }, games, 400, 300, 2), 200, 4));
        foreach (var look in Enum.GetValues<BoxLook>())
        {
            Assert.InRange(BoxArt.Label(new BoxStyle { Look = look }, games, true, 150, 2).PixelWidth, 60, 150);
            Assert.InRange(BoxArt.Label(new BoxStyle { Look = look }, games, false, 150, 2, closed: true).PixelWidth, 50, 150);
            BoxArt.Frame(new BoxStyle { Look = look }, games, 8, 8, 2);  // too small for a frame
        }
    }

    /// <summary>Loads the real XAML, because mistakes in it only show up when a window is created.</summary>
    [Fact]
    public void Windows_can_be_created()
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            var folder = Path.Combine(Path.GetTempPath(), "jaio-" + Guid.NewGuid().ToString("N"));
            try
            {
                // Not the real App: that one would start up fully, with the user's own desktop and data.
                var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/JustAnotherIconOrganizer;component/UI/Theme.xaml") });
                SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext(app.Dispatcher));
                using var controller = new Controller(new Store(folder), false,
                    new Platform(() => Both, () => Desktop(Icon("a", 23, 2)), _ => { }, () => false, () => DateTime.Now));
                controller.Data.Presets.Add(new Preset { Name = "Work", Layout = Save(Both, Icon("a", 23, 2)) });
                var profile = controller.ActiveProfile!;
                foreach (var last in new[] { null, Save(Both, Icon("a", 23, 2)) })
                {
                    profile.Last = last;
                    var prompt = new SetupPrompt(controller, new SetupQuestion(profile, last is null, last)) { Opacity = 0 };
                    prompt.Show();
                    prompt.UpdateLayout();
                    prompt.Close();
                }
                controller.Data.Triggers.Add(new Trigger { App = "obs64" });
                foreach (var kind in Enum.GetValues<TriggerKind>()) controller.Data.Triggers.Add(new Trigger { Kind = kind });
                var window = new MainWindow(controller) { Left = -30000, ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual };
                window.Show();
                DragOnTheMap(window, controller);
                EditAGroup(window, controller);
                UseTheDesktopPage(window, controller);
                TidyFiles(window, folder);
                RestoreFromTheWindow(window, controller, folder);
                FollowTheGuide(window, controller);
                ShowAFolder(controller, folder);
                var launcher = new Launcher(controller) { Opacity = 0, ShowActivated = false };
                launcher.Show();
                ((System.Windows.Controls.TextBox)launcher.FindName("SearchBox")).Text = "6*7";
                launcher.UpdateLayout();
                Assert.Equal("= 42", ((LaunchRow)((System.Windows.Controls.ListBox)launcher.FindName("Results")).Items[0]).Item.Name);
                ((System.Windows.Controls.TextBox)launcher.FindName("SearchBox")).Text = "apply w";
                Assert.True(Assert.Single(((System.Windows.Controls.ListBox)launcher.FindName("Results")).Items.Cast<LaunchRow>()).IsOurs);
                launcher.Close();
                foreach (var theme in Themes.All.Append(Themes.Mine))
                {
                    // Every theme must bring its own value for every colour.
                    Assert.Equal(Themes.All[0].Colors.Keys.Order(), theme.Colors.Keys.Order());
                    Themes.Apply(theme.Id);
                    DrawBoxes(theme);
                    foreach (var page in new[] { "NavPresets", "NavSort", "NavScreens", "NavAuto", "NavClean", "NavBoxes", "NavSettings" })
                    {
                        ((System.Windows.Controls.RadioButton)window.FindName(page)).IsChecked = true;
                        window.UpdateLayout();
                    }
                    foreach (var tab in new[] { "TabLoose", "TabPages", "TabFolders", "TabBoxes", "TabShortcuts" })
                    {
                        ((System.Windows.Controls.RadioButton)window.FindName(tab)).IsChecked = true;
                        window.UpdateLayout();
                    }
                }
            }
            catch (Exception e) { error = e; }
            finally { Remove(folder); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        Assert.True(error is null, error?.ToString());
    }

    /// <summary>Drags an icon to the other screen and draws an area, the way the mouse does.</summary>
    static void DragOnTheMap(MainWindow window, Controller controller)
    {
        _ = controller.RefreshAsync();
        for (var i = 0; i < 100 && controller.Kinds.Count == 0; i++)
        {
            var frame = new System.Windows.Threading.DispatcherFrame();
            window.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, () => frame.Continue = false);
            System.Windows.Threading.Dispatcher.PushFrame(frame);
            Thread.Sleep(10);
        }
        window.UpdateLayout();
        var map = (DesktopMap)window.FindName("Map");
        var bar = (UIElement)window.FindName("EditBar");
        void Drag(Pt from, Pt to)
        {
            Assert.True(map.Press(map.ToMap(from)));
            map.DragTo(map.ToMap(to));
            map.Release(map.ToMap(to));
        }

        Assert.False(map.Press(map.ToMap(new(3000, 1500))));  // nothing there
        string? dropped = null;
        map.IconDropped += (key, _) => dropped = key;
        Drag(new(60, 40), new(-1000, 600));
        Assert.Equal(Icon("a", 0, 0).Key, dropped);
        Assert.Equal(Visibility.Visible, bar.Visibility);

        ((System.Windows.Controls.RadioButton)window.FindName("NavSort")).IsChecked = true;
        window.UpdateLayout();
        ((System.Windows.Controls.Button)window.FindName("AreaButton")).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Assert.True(map.Drawing);
        Drag(new(-1000, 300), new(2000, 900));  // stays on the screen where it began
        Assert.False(map.Drawing);
        var area = controller.Data.Sort.Categories.Single(c => c.Id == "system").Area!;
        Assert.Equal(Side.Id, area.ScreenId);
        Assert.InRange(area.X + area.W, 0.99, 1.01);
    }

    /// <summary>Makes a group with a rule, sees the icon join it, pins the icon and deletes the group again.</summary>
    static void EditAGroup(MainWindow window, Controller controller)
    {
        void Click(string name) => ((System.Windows.Controls.Button)window.FindName(name)).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        var page = (UIElement)window.FindName("GroupPage");
        Click("NewGroupButton");
        window.UpdateLayout();
        Assert.Equal(Visibility.Visible, page.Visibility);
        var row = Assert.IsType<RuleRow>(((System.Windows.Controls.ItemsControl)window.FindName("RuleList")).Items[0]);
        row.Text = "a";
        ((System.Windows.Controls.TextBox)window.FindName("GroupNameBox")).Text = "Mine";
        window.UpdateLayout();
        var group = Assert.Single(controller.Data.Groups);
        Assert.Equal("Mine", group.Name);
        Assert.Single(((System.Windows.Controls.ListBox)window.FindName("GroupIcons")).Items);
        Click("AddRuleButton");
        Assert.Equal(2, group.Rules.Count);
        Click("GroupDoneButton");
        Assert.Equal(Visibility.Collapsed, page.Visibility);
        Assert.Equal("Mine", ((System.Windows.Controls.HeaderedContentControl)window.FindName("IconsPanel")).Header);
        Click("EditGroupButton");
        Click("DeleteGroupButton");
        Assert.Single(controller.Data.Groups);  // asks first
        Click("DeleteGroupButton");
        Assert.Empty(controller.Data.Groups);
        Assert.Equal(Visibility.Collapsed, page.Visibility);

        // One of the app's own groups: only its name and colour, and both can be undone.
        Click("EditGroupButton");
        var id = controller.Data.Sort.Categories[0].Id;
        var name = controller.Data.GroupOf(id).Name;
        ((System.Windows.Controls.TextBox)window.FindName("GroupNameBox")).Text = "Other name";
        Assert.Equal("Other name", controller.Data.GroupOf(id).Name);
        Assert.Equal(Visibility.Collapsed, ((UIElement)window.FindName("RulePanel")).Visibility);
        Click("DeleteGroupButton");
        Assert.Equal(name, controller.Data.GroupOf(id).Name);
        Click("GroupDoneButton");
        window.ShowRelease(new(new(9, 0, 0), "", new Dictionary<string, string>()));
    }

    static void Click(MainWindow window, string name) =>
        ((System.Windows.Controls.Button)window.FindName(name)).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));

    static void UseTheDesktopPage(MainWindow window, Controller controller)
    {
        ((System.Windows.Controls.RadioButton)window.FindName("NavBoxes")).IsChecked = true;
        ((System.Windows.Controls.RadioButton)window.FindName("TabPages")).IsChecked = true;
        Click(window, "AddPageButton");
        window.UpdateLayout();
        var row = Assert.IsType<PageRow>(Assert.Single(((System.Windows.Controls.ItemsControl)window.FindName("PageList")).Items));
        row.Groups.Single(g => g.Name == "Games").Show = true;
        row.Name = " Play ";
        var page = Assert.Single(controller.Data.Pages);
        Assert.Equal(("Play", "games"), (page.Name, Assert.Single(page.Groups)));
        controller.AddFolder(@"C:\Windows");
        window.UpdateLayout();
        var box = Assert.IsType<FolderRow>(Assert.Single(((System.Windows.Controls.ItemsControl)window.FindName("FolderList")).Items));
        box.Name = "Win";
        Assert.Equal("Win", controller.Data.Folders[0].Title);
        controller.RemoveFolder(controller.Data.Folders[0]);
        MakeTabs(window, controller);
    }

    static void MakeTabs(MainWindow window, Controller controller)
    {
        ((System.Windows.Controls.RadioButton)window.FindName("TabBoxes")).IsChecked = true;
        controller.Data.ShowBoxes = true;
        Click(window, "AddTabsButton");
        window.UpdateLayout();
        var list = (System.Windows.Controls.ItemsControl)window.FindName("TabList");
        TabsRow Row() => Assert.IsType<TabsRow>(Assert.Single(list.Items));
        foreach (var (name, state) in new[] { ("Games", "Tick one more group"), ("Internet", "Games | Internet") })
        {
            var check = Find<System.Windows.Controls.CheckBox>(list).Single(c => c.DataContext is TabRow r && r.Name == name);
            check.IsChecked = true;
            check.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            for (var i = 0; i < 300 && Row().State != state; i++) Pump(window);
            window.UpdateLayout();
            Assert.Equal(state, Row().State);
            Assert.True(Row().Groups.Single(g => g.Name == name).Show);
        }
        Assert.NotNull(controller.Data.Tabs.Single().Place);
    }

    static IEnumerable<T> Find<T>(DependencyObject from) where T : DependencyObject =>
        Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(from)).Select(i => VisualTreeHelper.GetChild(from, i)).SelectMany(c => Find<T>(c).Concat(c is T t ? [t] : []));

    static void Pump(MainWindow window)
    {
        var frame = new System.Windows.Threading.DispatcherFrame();
        window.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, () => frame.Continue = false);
        System.Windows.Threading.Dispatcher.PushFrame(frame);
        Thread.Sleep(10);
    }

    static void FollowTheGuide(MainWindow window, Controller controller)
    {
        UIElement Part(string name) => (UIElement)window.FindName(name);
        void Until(Func<bool> done) { for (var i = 0; i < 300 && !done(); i++) Pump(window); Assert.True(done()); window.UpdateLayout(); }
        var presets = controller.Data.Presets.Count;
        Click(window, "GuideButton");
        window.UpdateLayout();
        Assert.True(controller.Data.ShowGuide && Part("GuideSave").IsVisible);
        Assert.False(Part("MainParts").IsEnabled);
        ((System.Windows.Controls.TextBox)window.FindName("GuideName")).Text = "First";
        Click(window, "GuideSaveButton");
        Until(() => Part("GuideSort").IsVisible);
        Assert.Equal((presets + 1, "First"), (controller.Data.Presets.Count, controller.Data.Presets[^1].Name));
        Click(window, "GuideSortButton");
        Until(() => Part("GuideMore").IsVisible);
        ((System.Windows.Controls.CheckBox)window.FindName("GuideBoxes")).IsChecked = false;
        Click(window, "GuideDoneButton");
        Assert.False(controller.Data.ShowGuide || Part("GuideLayer").IsVisible || controller.Data.ShowBoxes);
        Assert.True(Part("MainParts").IsEnabled);

        window.ShowRelease(new(new(9, 0, 0), "", new Dictionary<string, string>()));
        Assert.Equal("Get version 9.0.0", ((System.Windows.Controls.Button)window.FindName("NewVersionButton")).Content);
    }

    static void RestoreFromTheWindow(MainWindow window, Controller controller, string folder)
    {
        controller.Data.Theme = "nier";
        controller.BackUp(Path.Combine(folder, "all.zip"));
        controller.Data.Theme = "";
        var work = window.RestoreAsync(Path.Combine(folder, "all.zip"), moveIcons: true);
        for (var i = 0; i < 300 && !work.IsCompleted; i++) Pump(window);
        Assert.True(work.IsCompletedSuccessfully);
        Assert.Equal("nier", Themes.Current.Id);
    }

    static void TidyFiles(MainWindow window, string folder)
    {
        window.ShowLoose([new(@"C:\Desk\a.pdf", "Document", folder, DateTime.Now), new(@"C:\Desk\b.pdf", "Document", folder, DateTime.Now)]);
        window.UpdateLayout();
        var button = (System.Windows.Controls.Button)window.FindName("MoveFilesButton");
        Assert.Equal("Move 2 files", button.Content);
        Click(window, "TickAllButton");
        Assert.False(button.IsEnabled);
        Click(window, "TickAllButton");
        Click(window, "MoveFilesButton");
        Assert.Equal("Sure? 2 will move", button.Content);  // asks first
    }

    static void ShowAFolder(Controller controller, string folder)
    {
        var inside = Directory.CreateDirectory(Path.Combine(folder, "Inside")).FullName;
        Directory.CreateDirectory(Path.Combine(inside, "Z folder"));
        foreach (var file in new[] { "b.txt", "a.lnk", "desktop.ini" }) File.WriteAllText(Path.Combine(inside, file), "");
        File.SetAttributes(Path.Combine(inside, "desktop.ini"), FileAttributes.Hidden);
        var box = new FolderBox { Folder = inside, Place = new(Main.Id, 0.1, 0.1, 0.3, 0.3) };
        var window = new FolderBoxWindow(controller, box);
        var tiles = (System.Windows.Controls.ListBox)window.FindName("Tiles");
        List<string> Names() => tiles.Items.Cast<FileTile>().Select(t => t.Name).ToList();
        void Until(Func<bool> done)
        {
            for (var i = 0; i < 300 && !done(); i++)
            {
                var frame = new System.Windows.Threading.DispatcherFrame();
                window.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, () => frame.Continue = false);
                System.Windows.Threading.Dispatcher.PushFrame(frame);
                Thread.Sleep(10);
            }
        }
        window.Update();
        Until(() => tiles.Items.Count == 3);
        Assert.Equal(["Z folder", "a", "b.txt"], Names());
        File.WriteAllText(Path.Combine(inside, "c.txt"), "");  // shows up by itself
        Until(() => tiles.Items.Count == 4);
        Assert.Contains("c.txt", Names());
        box.Folder = Path.Combine(folder, "Gone");
        window.Update();
        Until(() => tiles.Items.Count == 0);
        Assert.Contains("Can't find", ((System.Windows.Controls.TextBlock)window.FindName("Note")).Text);
        window.Close();
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern nint SendMessage(nint window, int message, nint w, nint l);

    [Fact]
    public void A_label_can_be_clicked_or_dragged()
    {
        const int move = 0x200, down = 0x201, up = 0x202, captureLost = 0x215;
        var at = new Pt(100, 100);
        var before = Shell.Pointer.Read;
        Shell.Pointer.Read = () => at;
        using var label = new Shell.LayeredWindow("test", clickThrough: false);
        try
        {
            var log = new List<string>();
            label.Clicked = () => log.Add("click");
            label.Dragging = (x, y) => log.Add($"drag {x},{y}");
            label.Dropped = (x, y) => log.Add($"drop {x},{y}");
            void Go(int message, int x = 0, int y = 0) { at = new(at.X + x, at.Y + y); SendMessage(label.Handle, message, 0, 0); }
            Go(down); Go(move, 2, 2); Go(up);
            Assert.Equal(["click"], log);
            log.Clear();
            Go(down); Go(move, 40, 0); Go(move, 0, 30); Go(up);
            Assert.Equal(["drag 40,0", "drag 40,30", "drop 40,30"], log);
            log.Clear();
            Go(down); Go(move, 40, 0); Go(captureLost); Go(up);  // called off, for example by Alt+Tab
            Assert.Equal(["drag 40,0", "drag 0,0"], log);
        }
        finally { Shell.Pointer.Read = before; }
    }

    [Theory]
    [InlineData(@"C:\Desk\a.txt", DragDropKeyStates.None, DragDropEffects.Move)]
    [InlineData(@"C:\Desk\a.txt", DragDropKeyStates.ControlKey, DragDropEffects.Copy)]
    [InlineData(@"D:\a.txt", DragDropKeyStates.None, DragDropEffects.Copy)]
    [InlineData(@"D:\a.txt", DragDropKeyStates.ShiftKey, DragDropEffects.Move)]
    [InlineData(@"C:\Box\a.txt", DragDropKeyStates.None, DragDropEffects.None)]
    [InlineData(@"C:\Box", DragDropKeyStates.None, DragDropEffects.None)]
    [InlineData(@"C:\", DragDropKeyStates.None, DragDropEffects.None)]
    public void Dropping_in_a_folder_box_does_what_Explorer_does(string file, DragDropKeyStates keys, DragDropEffects effect) =>
        Assert.Equal(effect, FolderBoxWindow.EffectOf([file], @"C:\Box", keys, DragDropEffects.All));

    [Theory]
    [InlineData(ModifierKeys.Control | ModifierKeys.Alt, Key.S, "Ctrl+Alt+S")]
    [InlineData(ModifierKeys.Control | ModifierKeys.Shift, Key.D1, "Ctrl+Shift+1")]
    [InlineData(ModifierKeys.Windows, Key.F5, "Win+F5")]
    [InlineData(ModifierKeys.None, Key.F13, "F13")]
    [InlineData(ModifierKeys.Shift, Key.S, null)]
    [InlineData(ModifierKeys.None, Key.S, null)]
    [InlineData(ModifierKeys.Control, Key.LeftCtrl, null)]
    public void Shortcuts_have_a_name_that_can_be_read_back(ModifierKeys modifiers, Key key, string? name)
    {
        Assert.Equal(name, Hotkeys.Describe(modifiers, key));
        if (name is null) return;
        Assert.True(Hotkeys.TryParse(name, out var m, out var k));
        Assert.Equal((modifiers, key), (m, k));
    }

    [Theory]
    [InlineData("")]
    [InlineData("Ctrl+")]
    [InlineData("Banana+S")]
    [InlineData("S")]
    public void Nonsense_shortcuts_are_refused(string name) => Assert.False(Hotkeys.TryParse(name, out _, out _));

    [Fact]
    public void The_program_behind_an_updater_is_found()
    {
        Assert.Equal("Discord", MainWindow.AppOf(new() { Target = @"C:\D\Update.exe", Arguments = "--processStart Discord.exe" }));
        Assert.Equal("obs64", MainWindow.AppOf(new() { Target = @"C:\OBS\obs64.exe" }));
        Assert.Null(MainWindow.AppOf(new() { Target = @"C:\chrome.exe", Arguments = "--app=https://x" }));
        Assert.Null(MainWindow.AppOf(new() { Target = "https://x" }));
    }
}
