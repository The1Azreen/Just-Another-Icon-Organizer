using System.Windows;
using IconOrganizer.Core;
using Forms = System.Windows.Forms;

namespace IconOrganizer.UI;

/// <summary>The icon next to the clock, with quick access to presets.</summary>
sealed class Tray : IDisposable
{
    readonly Forms.NotifyIcon _icon;

    public Tray(Controller controller, Action open, Action launch, Action quit, Func<Release?> newer, Action update)
    {
        using var image = Application.GetResourceStream(new Uri("pack://application:,,,/JustAnotherIconOrganizer;component/Assets/app.ico"))!.Stream;
        var menu = new Forms.ContextMenuStrip();
        menu.Opening += (_, e) =>
        {
            menu.Items.Clear();
            menu.Items.Add("Open", null, (_, _) => open());
            menu.Items.Add("Quick launcher", null, (_, _) => launch());
            if (newer() is { } release) menu.Items.Add(Updates.FileFor(release, Updates.Kind) is null ? $"Get version {release.Version}" : $"Update to version {release.Version}", null, (_, _) => update());
            menu.Items.Add(new Forms.ToolStripSeparator());
            foreach (var preset in controller.Data.Presets)
                menu.Items.Add($"Apply {preset.Name.Replace("&", "&&")}", null, async (_, _) => await controller.ApplyPresetAsync(preset));
            menu.Items.Add("Save current icons as preset", null, async (_, _) => await controller.SavePresetAsync($"Preset {DateTime.Now:d MMM HH:mm}"));
            if (controller.Data.Pages.Count > 0)
            {
                menu.Items.Add(new Forms.ToolStripSeparator());
                foreach (var page in controller.Data.Pages.Append(null))
                    menu.Items.Add(new Forms.ToolStripMenuItem(page is null ? "All icons" : page.Name.Replace("&", "&&"), null, async (_, _) => await controller.ShowPageAsync(page)) { Checked = controller.CurrentPage == page });
                menu.Items.Add(new Forms.ToolStripSeparator());
            }
            menu.Items.Add(controller.Data.IconsHidden ? "Show all icons again" : "Hide all icons", null, async (_, _) => await controller.ToggleIconsAsync());
            menu.Items.Add("Smart sort", null, async (_, _) => await controller.ApplySortAsync());
            menu.Items.Add(new Forms.ToolStripMenuItem("Undo", null, async (_, _) => await controller.UndoAsync()) { Enabled = controller.Data.Undo.Count > 0 });
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("Quit", null, (_, _) => quit());
            e.Cancel = false;
        };
        _icon = new Forms.NotifyIcon
        {
            Icon = new System.Drawing.Icon(image, Forms.SystemInformation.SmallIconSize),
            Text = "Just Another Icon Organizer",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _icon.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) open(); };
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
    }
}
