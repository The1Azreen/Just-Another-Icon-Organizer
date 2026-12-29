using System.Windows;
using IconOrganizer.Core;

namespace IconOrganizer.UI;

/// <summary>Asks what to do with the icons after screens were added or removed.</summary>
public partial class SetupPrompt : Window
{
    readonly Controller _controller;
    readonly SetupQuestion _question;

    public SetupPrompt(Controller controller, SetupQuestion question)
    {
        InitializeComponent();
        (_controller, _question) = (controller, question);
        var known = question.Profile.Last is not null;
        Panel.Header = known ? "Welcome back, screens!" : "New screen setup!";
        Message.Text = known ? "You've used these screens before. Where should your icons go?"
            : "I haven't seen these screens together before. Where should your icons go?";
        ScreensText.Text = question.Profile.Setup.Describe();
        BackButton.Visibility = known ? Visibility.Visible : Visibility.Collapsed;
        FitButton.Visibility = question.Previous is not null ? Visibility.Visible : Visibility.Collapsed;
        PresetBox.ItemsSource = controller.Data.Presets;
        PresetBox.SelectedItem = controller.Data.PresetById(question.Profile.PresetId) ?? controller.Data.Presets.LastOrDefault();
        PresetRow.Visibility = controller.Data.Presets.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        SizeChanged += (_, _) =>
        {
            Left = SystemParameters.WorkArea.Right - ActualWidth - 12;
            Top = SystemParameters.WorkArea.Bottom - ActualHeight - 12;
        };
    }

    async Task Answer(Layout? layout, SetupRule rule, string? presetId = null)
    {
        if (Always.IsChecked == true)
        {
            _question.Profile.Rule = rule;
            if (presetId is not null) _question.Profile.PresetId = presetId;
            _controller.Save();
        }
        Close();
        await _controller.AnswerAsync(layout);
        _controller.NotifyChanged();
    }

    async void Back_Click(object s, RoutedEventArgs e) => await Answer(_question.Profile.Last, SetupRule.RestoreLast);
    // From now on these screens have a layout of their own, so "always" means bringing that one back.
    async void Fit_Click(object s, RoutedEventArgs e) => await Answer(_question.Previous, SetupRule.RestoreLast);
    async void Leave_Click(object s, RoutedEventArgs e) => await Answer(null, SetupRule.Nothing);

    async void Preset_Click(object s, RoutedEventArgs e)
    {
        if (PresetBox.SelectedItem is Preset preset) await Answer(preset.Layout, SetupRule.UsePreset, preset.Id);
    }
}
