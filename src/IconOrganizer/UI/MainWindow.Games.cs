using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using IconOrganizer.Core;

namespace IconOrganizer.UI;

/// <summary>The user's games that aren't installed.</summary>
public partial class MainWindow
{
    sealed record StoreChoice(string? Id, string Name);

    GameList? _games;
    Dictionary<string, double> _installs = [];
    bool _readingGames;
    /// <summary>Follows downloads, only while the page is open.</summary>
    readonly DispatcherTimer _gameTimer = new() { Interval = TimeSpan.FromSeconds(4) };

    async Task LoadGamesAsync()
    {
        if (_readingGames) return;
        _readingGames = true;
        if (_games is null) (NoGames.Text, NoGames.Visibility) = ("Looking for your games...", Visibility.Visible);
        try
        {
            var (list, installs) = await _controller.FindGamesAsync();
            ShowGames(list, installs);
        }
        finally { _readingGames = false; }
    }

    internal void ShowGames(GameList list, Dictionary<string, double> installs)
    {
        (_games, _installs) = (list, installs);
        // Only offer launchers that have something.
        var old = (StoreBox.SelectedItem as StoreChoice)?.Id;
        List<StoreChoice> stores = [new(null, "All launchers"), .. GameStore.All.Where(s => list.Games.Any(g => g.Store == s.Id)).Select(s => new StoreChoice(s.Id, s.Name))];
        _filling = true;
        StoreBox.ItemsSource = stores;
        StoreBox.SelectedItem = stores.FirstOrDefault(s => s.Id == old) ?? stores[0];
        _filling = false;
        ListGames();
        if (list.Problems.Count > 0) Say($"Couldn't read the games of {string.Join(" and ", list.Problems)}", true);
    }

    void ListGames()
    {
        if (_games is null) return;
        var games = Games.NotInstalled(_games.Games, _installs, GameSearch.Text, (StoreBox.SelectedItem as StoreChoice)?.Id, (GameOrder)Math.Max(0, GameOrderBox.SelectedIndex));
        GameList.ItemsSource = games.Select(g => new GameRow(g, _installs.TryGetValue(g.Key, out var done) ? done : null)).ToList();
        GameCount.Text = games.Count == 1 ? "1 game" : $"{games.Count} games";
        NoGames.Text = _games.Games.Count == 0
            ? "No games found. This page shows your Steam games, and those in GOG Galaxy: GOG's own, and games from Epic, Amazon and Ubisoft if you linked them there. Open the launcher once, so it knows your games."
            : GameSearch.Text.Trim().Length > 0 ? "None of your games that aren't installed is called that." : "Everything you own here is installed.";
        NoGames.Visibility = Seen(games.Count == 0);
    }

    async void GameTimer_Tick(object? s, EventArgs e)
    {
        if (!IsVisible || WindowState == WindowState.Minimized || _games is null || _readingGames) return;
        var installs = await _controller.ReadInstallsAsync();
        if (installs.Count == _installs.Count && installs.All(i => _installs.TryGetValue(i.Key, out var old) && Math.Abs(old - i.Value) < 0.005)) return;
        // Rebuild the list only when a game comes or goes, so that it doesn't jump while someone reads it.
        var same = installs.Count == _installs.Count && installs.All(i => _installs.TryGetValue(i.Key, out var old) && old >= 1 == i.Value >= 1);
        _installs = installs;
        if (same) foreach (var row in GameList.Items.Cast<GameRow>()) row.Update(installs.TryGetValue(row.Game.Key, out var done) ? done : null);
        else ListGames();
    }

    void FillGames()
    {
        GameIconsBox.IsChecked = Data.GameIcons;
        NintendoBox.IsChecked = Data.UseNintendo;
        NintendoPanel.Visibility = Seen(Data.UseNintendo);
        NintendoButton.Content = Data.Nintendo is null ? "Sign in to Nintendo" : "Update list";
        NintendoText.Text = Data.Nintendo is { } n ? $"{(n.Games.Count == 1 ? "1 game" : $"{n.Games.Count} games")}, updated {n.Updated:d MMM yyyy}" : "No games read yet";
    }

    void GameIcons_Changed(object s, RoutedEventArgs e)
    {
        if (_filling) return;
        Data.GameIcons = GameIconsBox.IsChecked == true;
        _controller.Save();
    }

    async void Nintendo_Changed(object s, RoutedEventArgs e)
    {
        if (_filling) return;
        await _controller.UseNintendoAsync(NintendoBox.IsChecked == true);
    }

    void NintendoSignIn_Click(object s, RoutedEventArgs e)
    {
        var window = new NintendoWindow(_controller.NintendoFolder) { Owner = this };
        if (window.ShowDialog() != true || window.Library is not { } library) return;
        _controller.SetNintendo(library);
        Say(library.Games.Count == 0 ? "Nintendo has no digital games for this account" : $"Found {library.Games.Count} Nintendo games. They are on the Games page", false);
    }

    void GameSearch_Changed(object s, TextChangedEventArgs e) { if (!_filling) ListGames(); }
    void GameFilter_Changed(object s, SelectionChangedEventArgs e) { if (!_filling) ListGames(); }
    void LookForGames_Click(object s, RoutedEventArgs e) => _ = LoadGamesAsync();
    void InstallGame_Click(object s, RoutedEventArgs e) { if ((s as FrameworkElement)?.DataContext is GameRow row) _controller.InstallGame(row.Game); }
}

sealed class GameRow(Game game, double? done) : System.ComponentModel.INotifyPropertyChanged
{
    static readonly string[] Tiles = ["#4FA8FF", "#B48CFF", "#FF8A5C", "#3FBF8A", "#E0609A", "#C79A2E"];
    readonly GameStore _store = GameStore.Get(game.Store)!;
    double? _done = done;
    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;

    public Game Game => game;
    public string Name => game.Name;
    public string Letter => game.Name[..1].ToUpperInvariant();
    public Brush Tile => DesktopMap.Frozen(Tiles[game.Name.Sum(c => c) % Tiles.Length]);
    public string Action => _store.Action;
    public string Hint => _store.Action switch
    {
        "Install" => $"Opens {_store.Name}, which asks where to install it", "Open" => "Opens the game in GOG Galaxy. Press Install there.",
        _ => "Opens the game's page at Nintendo. It can only be played on a Switch.",
    };
    public string ActionName => $"{Action} {game.Name}";
    public Visibility ActionVisible => _done is null ? Visibility.Visible : Visibility.Collapsed;
    public Visibility ProgressVisible => _done is null ? Visibility.Collapsed : Visibility.Visible;
    public string Progress => _done is > 0 ? $"Installing {_done:P0}" : "Waiting";
    public string About => string.Join("  ·  ", new[]
    {
        _store.Name,
        game.Minutes >= 60 ? $"played {game.Minutes / 60} h" : game.Minutes > 0 ? $"played {game.Minutes} min" : game.Store == "steam" ? "never played" : null,  // the others don't know for sure
        game.Played is { } day ? $"last {day:MMM yyyy}" : null,
    }.OfType<string>());

    /// <summary>Loaded when the row comes into view.</summary>
    public ImageSource? Image
    {
        get
        {
            if (!File.Exists(game.Picture)) return null;
            try
            {
                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.DecodePixelWidth = 64;
                image.UriSource = new Uri(game.Picture!);
                image.EndInit();
                image.Freeze();
                return image;
            }
            catch (Exception e) when (e is IOException or NotSupportedException or UnauthorizedAccessException or ArgumentException or FormatException) { return null; }
        }
    }

    public void Update(double? done)
    {
        if (_done == done) return;
        _done = done;
        foreach (var name in new[] { nameof(ActionVisible), nameof(ProgressVisible), nameof(Progress) }) PropertyChanged?.Invoke(this, new(name));
    }
}
