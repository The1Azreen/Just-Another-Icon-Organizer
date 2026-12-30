using System.Windows;
using IconOrganizer.Core;

namespace IconOrganizer.UI;

/// <summary>Asks what to do with the icons after screens were added or removed.</summary>
public partial class SetupPrompt : Window
{
    readonly Controller _controller;
    readonly SetupQuestion _question;
    bool _done;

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
        // Closing it without choosing, for example with Alt+F4, means leaving the icons alone.
        Closed += async (_, _) => { if (!_done) await _controller.AnswerAsync(null); };
    }

    /// <summary>Closes the question without an answer, because it no longer applies or the app is quitting.</summary>
    public void Withdraw()
    {
        if (_done) return;
        _done = true;
        Close();
    }

    async Task Answer(Func<Task> answer, SetupRule rule, string? presetId = null)
    {
        _done = true;
        if (Always.IsChecked == true)
        {
            _question.Profile.Rule = rule;
            if (presetId is not null) _question.Profile.PresetId = presetId;
            _controller.Save();
        }
        Close();
        await answer();
        _controller.NotifyChanged();
    }

    async void Back_Click(object s, RoutedEventArgs e) => await Answer(() => _controller.AnswerAsync(_question.Profile, "Your icons are back where they were"), SetupRule.RestoreLast);
    // From now on these screens have a layout of their own, so "always" means bringing that one back.
    async void Fit_Click(object s, RoutedEventArgs e) => await Answer(() => _controller.AnswerAsync(_question.Previous), SetupRule.RestoreLast);
    async void Leave_Click(object s, RoutedEventArgs e) => await Answer(() => _controller.AnswerAsync(null), SetupRule.Nothing);

    async void Preset_Click(object s, RoutedEventArgs e)
    {
        if (PresetBox.SelectedItem is Preset preset) await Answer(() => _controller.AnswerAsync(preset.Layout), SetupRule.UsePreset, preset.Id);
    }
}
