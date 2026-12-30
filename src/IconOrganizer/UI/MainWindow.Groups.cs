using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using IconOrganizer.Core;
using Microsoft.Win32;

namespace IconOrganizer.UI;

/// <summary>The user's own groups with their rules, and pinned icons.</summary>
public partial class MainWindow
{
    CustomGroup? _editing;
    DispatcherTimer? _groupReset;

    CustomGroup? CustomGroupOf(string id) => Data.Groups.FirstOrDefault(g => g.Id == id);

    void NewGroup_Click(object s, RoutedEventArgs e)
    {
        ForgetEdits("sort");
        var group = _controller.AddGroup();
        _group = group.Id;
        Fill();  // the list still has the old one selected
        EditGroup(group);
        Keyboard.Focus(GroupNameBox);
        GroupNameBox.SelectAll();
    }

    void EditGroup_Click(object s, RoutedEventArgs e) { if (CustomGroupOf(_group) is { } group) EditGroup(group); }

    void EditGroup(CustomGroup group)
    {
        StopDrawing();
        _editing = group;
        MapPages.Visibility = Visibility.Collapsed;
        GroupPage.Visibility = Visibility.Visible;
        FillGroupPage(rules: true);
    }

    void GroupDone_Click(object s, RoutedEventArgs e) => CloseGroupPage();

    // Its button is already checked, so only a click tells that the user wants to go back.
    void NavSort_Click(object s, RoutedEventArgs e) => CloseGroupPage();

    void CloseGroupPage()
    {
        if (_editing is null) return;
        _editing = null;
        ResetGroupDelete();
        GroupPage.Visibility = Visibility.Collapsed;
        MapPages.Visibility = Visibility.Visible;
        Fill();
    }

    void FillGroupPage(bool rules = false)
    {
        if (_editing is not { } group) return;
        var before = _filling;
        _filling = true;
        GroupPage.Header = $"Group: {group.Name}";
        if (!GroupNameBox.IsKeyboardFocused) GroupNameBox.Text = group.Name;
        GroupColor.Fill = DesktopMap.Frozen(group.Color);
        // While typing, the row must not be replaced.
        if (rules) RuleList.ItemsSource = group.Rules.Select(r => new RuleRow(r, GroupEdited, RuleKindChanged)).ToList();
        var icons = _controller.Desktop.Icons.Where(i => _controller.CategoryOf(i.Key) == group.Id).OrderBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(i => new GroupIconRow(i.Name, _controller.Kinds[i.Key].Reason, _controller.Images.GetValueOrDefault(i.Key))).ToList();
        GroupIcons.ItemsSource = icons;
        GroupIconCount.Text = icons.Count switch { 0 => "No icon fits yet", 1 => "1 icon belongs to it now", var n => $"{n} icons belong to it now" };
        _filling = before;
    }

    void GroupEdited()
    {
        ForgetEdits("sort");
        _controller.GroupsChanged();
    }

    void RuleKindChanged() => Dispatcher.BeginInvoke(() => { GroupEdited(); FillGroupPage(rules: true); });

    void GroupName_Changed(object s, TextChangedEventArgs e)
    {
        if (_filling || _editing is not { } group || GroupNameBox.Text.Trim() is not { Length: > 0 } name) return;
        group.Name = name;
        _controller.Save();
        _controller.NotifyChanged();
    }

    void GroupColor_Click(object s, RoutedEventArgs e)
    {
        if (_editing is not { } group || AskColor(group.Color) is not { } color) return;
        group.Color = color;
        GroupEdited();
    }

    void AddRule_Click(object s, RoutedEventArgs e)
    {
        if (_editing is not { } group) return;
        group.Rules.Add(new());
        GroupEdited();
        FillGroupPage(rules: true);
    }

    void RemoveRule_Click(object s, RoutedEventArgs e)
    {
        if (_editing is not { } group || (s as FrameworkElement)?.DataContext is not RuleRow row) return;
        group.Rules.Remove(row.Rule);
        GroupEdited();
        FillGroupPage(rules: true);
    }

    void RuleFolder_Click(object s, RoutedEventArgs e)
    {
        if ((s as FrameworkElement)?.DataContext is not RuleRow row) return;
        var dialog = new OpenFolderDialog { Title = "Which folder are the programs or files in?" };
        if (dialog.ShowDialog(this) != true) return;
        row.Rule.Text = dialog.FolderName;
        GroupEdited();
        FillGroupPage(rules: true);
    }

    void DeleteGroup_Click(object s, RoutedEventArgs e)
    {
        if (_editing is not { } group) return;
        if (_groupReset is null)
        {
            DeleteGroupButton.Content = "Sure?";
            _groupReset = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
            _groupReset.Tick += (_, _) => ResetGroupDelete();
            _groupReset.Start();
            return;
        }
        ForgetEdits("sort");
        CloseGroupPage();
        _controller.DeleteGroup(group);
    }

    void ResetGroupDelete()
    {
        _groupReset?.Stop();
        _groupReset = null;
        DeleteGroupButton.Content = "Delete group";
    }

    // ---- Pinned icons ----

    void Pin_Click(object s, RoutedEventArgs e) { if ((s as FrameworkElement)?.DataContext is IconRow row) TogglePin(row.Key); }

    void TogglePin(string key)
    {
        ForgetEdits(View);  // the changed preview may have moved it
        _ = _controller.TogglePinAsync(key);
    }

    // ---- New versions ----

    Release? _release;

    public void ShowRelease(Release release)
    {
        _release = release;
        NewVersionButton.Content = $"Get version {release.Version}";
        NewVersionButton.Visibility = Visibility.Visible;
    }

    void NewVersion_Click(object s, RoutedEventArgs e) { if (_release is { } release) Updates.Open(release); }
}
