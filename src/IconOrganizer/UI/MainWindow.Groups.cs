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
    /// <summary>The group on the group page. Those the app comes with have no rules to edit.</summary>
    string? _edited;
    CustomGroup? _editing => _edited is { } id ? CustomGroupOf(id) : null;
    DispatcherTimer? _groupReset;

    CustomGroup? CustomGroupOf(string id) => Data.Groups.FirstOrDefault(g => g.Id == id);

    void NewGroup_Click(object s, RoutedEventArgs e)
    {
        ForgetEdits("sort");
        var group = _controller.AddGroup();
        _group = group.Id;
        Fill();  // the list still has the old one selected
        EditGroup(group.Id);
        Keyboard.Focus(GroupNameBox);
        GroupNameBox.SelectAll();
    }

    void EditGroup_Click(object s, RoutedEventArgs e) => EditGroup(_group);

    void EditGroup(string group)
    {
        StopDrawing();
        _edited = group;
        MapPages.Visibility = Visibility.Collapsed;
        GroupPage.Visibility = Visibility.Visible;
        FillGroupPage(rules: true);
    }

    void GroupDone_Click(object s, RoutedEventArgs e) => CloseGroupPage();

    // Its button is already checked, so only a click tells that the user wants to go back.
    void NavSort_Click(object s, RoutedEventArgs e) => CloseGroupPage();

    void CloseGroupPage()
    {
        if (_edited is null) return;
        _edited = null;
        ResetGroupDelete();
        GroupPage.Visibility = Visibility.Collapsed;
        MapPages.Visibility = Visibility.Visible;
        Fill();
    }

    void FillGroupPage(bool rules = false)
    {
        if (_edited is not { } id) return;
        var (group, own) = (Data.GroupOf(id), _editing);
        var before = _filling;
        _filling = true;
        GroupPage.Header = $"Group: {group.Name}";
        if (!GroupNameBox.IsKeyboardFocused) GroupNameBox.Text = group.Name;
        GroupColor.Fill = DesktopMap.Frozen(group.Color);
        // While typing, the row must not be replaced.
        foreach (var part in new FrameworkElement[] { GroupHint, RulePanel, AddRuleButton, MoveToPanel }) part.Visibility = own is null ? Visibility.Collapsed : Visibility.Visible;
        if (!MoveToBox.IsKeyboardFocused) MoveToBox.Text = own?.MoveTo ?? "";
        if (_groupReset is null) DeleteGroupButton.Content = DeleteText;
        DeleteGroupButton.IsEnabled = own is not null || Data.GroupLooks.ContainsKey(id);
        if (rules && own is not null) RuleList.ItemsSource = own.Rules.Select(r => new RuleRow(r, GroupEdited, RuleKindChanged)).ToList();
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
        if (_filling || _edited is not { } id || GroupNameBox.Text.Trim() is not { Length: > 0 } name) return;
        if (_editing is { } group) group.Name = name;
        else LookOf(id).Name = name;
        _controller.Save();
        _controller.NotifyChanged();
    }

    void GroupColor_Click(object s, RoutedEventArgs e)
    {
        if (_edited is not { } id || AskColor(Data.GroupOf(id).Color) is not { } color) return;
        if (_editing is { } group) group.Color = color;
        else LookOf(id).Color = color;
        GroupEdited();
    }

    GroupLook LookOf(string id)
    {
        if (!Data.GroupLooks.TryGetValue(id, out var look)) Data.GroupLooks[id] = look = new();
        return look;
    }

    void MoveTo_Click(object s, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "Where should loose files of this group go?" };
        if (_editing is null || dialog.ShowDialog(this) != true) return;
        MoveToBox.Text = dialog.FolderName;
        MoveTo_Changed(s, null);
    }

    void MoveTo_Changed(object s, KeyboardFocusChangedEventArgs? e)
    {
        if (_filling || _editing is not { } group || MoveToBox.Text.Trim().Trim('"') is not { } folder || folder == group.MoveTo) return;
        if (folder.Length > 0 && !Path.IsPathFullyQualified(Environment.ExpandEnvironmentVariables(folder)))
        {
            Say(@"Write the whole folder, such as D:\Invoices", true);
            Dispatcher.BeginInvoke(() => FillGroupPage());
            return;
        }
        group.MoveTo = folder;
        _controller.Save();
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
        if (_edited is not { } id) return;
        if (_editing is not { } group)
        {
            Data.GroupLooks.Remove(id);
            GroupEdited();
            return;
        }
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
        DeleteGroupButton.Content = DeleteText;
    }

    string DeleteText => _edited is null || _editing is not null ? "Delete group" : "Reset name and colour";

    // ---- Pinned icons ----

    void Pin_Click(object s, RoutedEventArgs e) { if ((s as FrameworkElement)?.DataContext is IconRow row) TogglePin(row.Key); }

    void PinGroup_Click(object s, RoutedEventArgs e)
    {
        ForgetEdits(View);
        _ = _controller.TogglePinGroupAsync(_group);
    }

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
