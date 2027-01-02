using System.Diagnostics;
using System.Net.Http;
using System.Windows;
using IconOrganizer.Core;

namespace IconOrganizer.UI;

/// <summary>The guide for someone new, and installing a newer version.</summary>
public partial class MainWindow
{
    // ---- Guide ----

    int _step;

    public void StartGuide()
    {
        if (GuideLayer.Visibility == Visibility.Visible) return;
        Data.ShowGuide = true;
        GuideLayer.Visibility = Visibility.Visible;
        // The page behind it can't be used meanwhile, also not with Tab.
        MainParts.IsEnabled = TaskBar.IsEnabled = false;
        GuideName.Text = Data.Presets.Count == 0 ? "My desktop" : $"Before {DateTime.Now:d MMM}";
        GoTo(1);
    }

    void GoTo(int step)
    {
        _step = step;
        GuideCard.Header = $"Welcome! ({step} of 3)";
        GuideSave.Visibility = Seen(step == 1);
        GuideSort.Visibility = Seen(step == 2);
        GuideMore.Visibility = Seen(step == 3);
        if (step == 2) DrawGuideMap();
        if (step == 3)
        {
            _filling = true;
            GuideTheme.ItemsSource = Themes.All;
            GuideTheme.SelectedItem = ChoiceOf(Data.Theme);
            GuideStart.IsChecked = Autostart.Enabled;
            GuideBoxes.IsChecked = Data.ShowBoxes;
            _filling = false;
        }
    }

    void DrawGuideMap()
    {
        if (GuideLayer.Visibility != Visibility.Visible || _step != 2) return;
        GuideMap.Show(_controller.Setup, MapIcons(_controller.PlanSort().Targets, sorting: true), _controller.Desktop.IconSize);
    }

    async void GuideSave_Click(object s, RoutedEventArgs e)
    {
        var name = GuideName.Text.Trim();
        await Busy(() => _controller.SavePresetAsync(name.Length == 0 ? "My desktop" : name));
        GoTo(2);
    }

    void GuideNext_Click(object s, RoutedEventArgs e) => GoTo(_step + 1);

    async void GuideSort_Click(object s, RoutedEventArgs e)
    {
        await Busy(_controller.ApplySortAsync);
        GoTo(3);
    }

    void GuideTheme_Changed(object s, RoutedEventArgs e)
    {
        if (_filling || GuideTheme.SelectedItem is not Theme theme) return;
        Data.Theme = theme.Id;
        ThemeChanged();
    }

    void GuideDone_Click(object s, RoutedEventArgs e)
    {
        if (Autostart.Enabled != (GuideStart.IsChecked == true)) Autostart.Enabled = GuideStart.IsChecked == true;
        Data.ShowBoxes = GuideBoxes.IsChecked == true;
        EndGuide();
        BoxesChanged();
    }

    void GuideSkip_Click(object s, RoutedEventArgs e) => EndGuide();

    void EndGuide()
    {
        Data.ShowGuide = false;
        _controller.Save();
        GuideLayer.Visibility = Visibility.Collapsed;
        MainParts.IsEnabled = TaskBar.IsEnabled = true;
        Fill();
    }

    void Guide_Click(object s, RoutedEventArgs e) => StartGuide();

    // ---- New version ----

    bool _updating;
    /// <summary>The newer version took over, so this one has to close.</summary>
    public event Action? Replaced;

    public void ShowRelease(Release release)
    {
        _release = release;
        NewVersionButton.Content = Updates.FileFor(release, Updates.Kind) is null ? $"Get version {release.Version}" : $"Update to {release.Version}";
        NewVersionButton.Visibility = Visibility.Visible;
    }

    async void NewVersion_Click(object s, RoutedEventArgs e) => await UpdateAsync();

    /// <summary>Installs the newer version, or opens its page when this copy can't be replaced.</summary>
    public async Task UpdateAsync()
    {
        if (_release is not { } release || _updating) return;
        var other = _controller.Folder == Store.DefaultFolder ? null : _controller.Folder;
        // The installer opens the app again with its usual data.
        if (Updates.FileFor(release, Updates.Kind) is null || other is not null && Updates.Kind == Copy.Installed) { Updates.Open(release); return; }
        _updating = true;
        NewVersionButton.IsEnabled = false;
        try
        {
            var progress = new Progress<double>(p => NewVersionButton.Content = p < 1 ? $"Downloading {p:0%}" : "Installing...");
            if (await Updates.InstallAsync(release, IsVisible, other, progress)) { Replaced?.Invoke(); return; }
            Say("The new version wasn't installed", true);
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or IOException or UnauthorizedAccessException or InvalidDataException or System.ComponentModel.Win32Exception)
        {
            Trace.WriteLine(error);
            Say($"Couldn't update: {error.Message}", true);
        }
        _updating = false;
        NewVersionButton.IsEnabled = true;
        // Another try may work, but getting it by hand always does.
        NewVersionButton.Content = $"Get version {release.Version}";
        _release = release with { Files = new Dictionary<string, string>() };
    }
}
