using System.Windows;
using System.Windows.Threading;
using IconOrganizer.Core;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace IconOrganizer.UI;

/// <summary>A small browser on Nintendo's page. It closes by itself once the page has given the list of games.</summary>
public partial class NintendoWindow : Window
{
    readonly string _folder;
    readonly WebView2 _view = new();
    /// <summary>Gives up when the page doesn't answer.</summary>
    readonly DispatcherTimer _patience = new() { Interval = TimeSpan.FromSeconds(90) };
    bool _asked;

    public NintendoLibrary? Library { get; private set; }
    /// <summary>Lets a test put a pretend page in place of Nintendo's.</summary>
    internal Action<CoreWebView2>? Prepare { get; init; }

    public NintendoWindow(string folder)
    {
        InitializeComponent();
        _folder = folder;
        _patience.Tick += (_, _) => Tell("Nintendo's page takes too long to answer.");
        Loaded += async (_, _) => await StartAsync();
        Closed += (_, _) => { _patience.Stop(); _view.Dispose(); };
    }

    async Task StartAsync()
    {
        try
        {
            Browser.Content = _view;
            Browser.Visibility = Visibility.Hidden;
            await _view.EnsureCoreWebView2Async(await CoreWebView2Environment.CreateAsync(null, _folder));
        }
        catch (Exception e) when (e is WebView2RuntimeNotFoundException or DllNotFoundException)
        {
            Tell("This needs Microsoft Edge WebView2, which comes with Windows 11. You can get it from Microsoft's website.", again: false);
            return;
        }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or InvalidOperationException or UnauthorizedAccessException or IOException)
        {
            if (IsLoaded) Tell($"Couldn't open the browser: {e.Message}", again: false);
            return;
        }
        var web = _view.CoreWebView2;
        web.Settings.AreDevToolsEnabled = false;
        web.Settings.AreHostObjectsAllowed = false;
        web.Settings.IsPasswordAutosaveEnabled = false;
        web.Settings.IsGeneralAutofillEnabled = false;
        web.Settings.IsStatusBarEnabled = false;
        web.NavigationStarting += (_, e) =>
        {
            if (!e.Uri.StartsWith("https://", StringComparison.OrdinalIgnoreCase) && e.Uri != "about:blank") e.Cancel = true;
        };
        web.SourceChanged += (_, _) => Address.Text = web.Source;
        web.NavigationCompleted += async (_, e) => await ArrivedAsync(e);
        web.WebMessageReceived += (_, e) => Answered(e);
        web.DownloadStarting += (_, e) => e.Cancel = true;
        Prepare?.Invoke(web);
        web.Navigate(Nintendo.Page);
    }

    async Task ArrivedAsync(CoreWebView2NavigationCompletedEventArgs e)
    {
        var web = _view.CoreWebView2;
        if (!e.IsSuccess)
        {
            // Pages that send the browser on to another one end up here as well.
            if (e.WebErrorStatus is not CoreWebView2WebErrorStatus.OperationCanceled) Tell("Couldn't open Nintendo's page. Are you online?");
            return;
        }
        if (!Nintendo.IsPage(web.Source))
        {
            Note.Visibility = Visibility.Collapsed;
            Browser.Visibility = Visibility.Visible;
            return;
        }
        if (_asked) return;
        _asked = true;
        Tell("Signed in. Reading your games...", again: null);
        _patience.Start();
        await web.ExecuteScriptAsync(Nintendo.Script);
    }

    void Answered(CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (!_asked || !Nintendo.IsPage(e.Source)) return;
        try { Library = Nintendo.Read(e.WebMessageAsJson, DateTime.Now); }
        catch (InvalidDataException problem) { Tell(problem.Message + "."); return; }
        DialogResult = true;
    }

    /// <param name="again">Whether trying again can help; null while there is nothing to decide.</param>
    void Tell(string text, bool? again = true)
    {
        _patience.Stop();
        NoteText.Text = text;
        NoteButtons.Visibility = again is null ? Visibility.Collapsed : Visibility.Visible;
        AgainButton.Visibility = again == true ? Visibility.Visible : Visibility.Collapsed;
        Note.Visibility = Visibility.Visible;
        Browser.Visibility = Visibility.Hidden;  // a browser covers everything in front of it
    }

    void Again_Click(object s, RoutedEventArgs e)
    {
        _asked = false;
        Tell("Opening Nintendo's page...", again: null);
        _view.CoreWebView2.Navigate(Nintendo.Page);
    }

    void Close_Click(object s, RoutedEventArgs e) => Close();
}
