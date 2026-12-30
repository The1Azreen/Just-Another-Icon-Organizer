using System.Windows;
using System.Windows.Input;
using IconOrganizer.UI;
using Trigger = IconOrganizer.Core.Trigger;
using static IconOrganizer.Tests.TestData;

namespace IconOrganizer.Tests;

public class WindowTests
{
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
                controller.Data.Triggers.Add(new Trigger { Kind = TriggerKind.Time });
                var window = new MainWindow(controller) { Left = -30000, ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual };
                window.Show();
                DragOnTheMap(window, controller);
                EditAGroup(window, controller);
                var launcher = new Launcher(controller) { Opacity = 0, ShowActivated = false };
                launcher.Show();
                launcher.UpdateLayout();
                launcher.Close();
                foreach (var theme in Themes.All.Append(Themes.Mine))
                {
                    // Every theme must bring its own value for every colour.
                    Assert.Equal(Themes.All[0].Colors.Keys.Order(), theme.Colors.Keys.Order());
                    Themes.Apply(theme.Id);
                    foreach (var page in new[] { "NavPresets", "NavSort", "NavScreens", "NavAuto", "NavClean", "NavBoxes", "NavSettings" })
                    {
                        ((System.Windows.Controls.RadioButton)window.FindName(page)).IsChecked = true;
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
        window.ShowRelease(new(new(9, 0, 0), ""));
    }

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
