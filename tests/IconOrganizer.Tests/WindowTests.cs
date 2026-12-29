using System.Windows;
using IconOrganizer.UI;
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
                var app = new App();
                app.InitializeComponent();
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
                _ = new MainWindow(controller);
            }
            catch (Exception e) { error = e; }
            finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        Assert.True(error is null, error?.ToString());
    }
}
