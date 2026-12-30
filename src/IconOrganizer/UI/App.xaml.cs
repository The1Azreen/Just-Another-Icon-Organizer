using System.Windows;
using System.Windows.Threading;
using IconOrganizer.Core;
using IconOrganizer.Shell;

namespace IconOrganizer.UI;

public partial class App : Application
{
    const string InstanceName = "JustAnotherIconOrganizer.Running";
    Mutex? _instance;
    Controller? _controller;
    MainWindow? _window;
    Tray? _tray;
    SetupPrompt? _prompt;
    DesktopBoxes? _boxes;

    /// <summary>Written out because the Main that WPF generates can go missing when a build reuses files from a publish.</summary>
    [STAThread]
    static void Main()
    {
        var app = new App();
        app.InitializeComponent();
        app.Run();
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var toTray = e.Args.Contains("--tray");
        // "--data <folder>" keeps a separate set of data, for trying things out.
        var at = Array.IndexOf(e.Args, "--data");
        var folder = at >= 0 && at + 1 < e.Args.Length ? e.Args[at + 1] : Store.DefaultFolder;

        _instance = new Mutex(true, InstanceName, out var first);
        var showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, InstanceName + ".Show");
        if (!first)
        {
            showSignal.Set();  // the running copy opens its window
            Shutdown();
            return;
        }

        DispatcherUnhandledException += (_, args) =>
        {
            args.Handled = true;
            System.Diagnostics.Trace.WriteLine(args.Exception);
            MessageBox.Show(args.Exception.Message, "Just Another Icon Organizer", MessageBoxButton.OK, MessageBoxImage.Error);
        };

        _controller = new Controller(new Store(folder), startedWithWindows: toTray);
        _window = new MainWindow(_controller);
        _window.CloseRequested += Quit;
        MainWindow = _window;
        _tray = new Tray(_controller, _window.Open, Quit);
        _controller.Asked += q =>
        {
            _prompt?.Withdraw();
            _prompt = new SetupPrompt(_controller, q);
            _prompt.Show();
        };
        _controller.QuestionWithdrawn += () => { _prompt?.Withdraw(); _prompt = null; };

        _boxes = new DesktopBoxes(_controller);

        ThreadPool.RegisterWaitForSingleObject(showSignal, (_, _) => Dispatcher.BeginInvoke(_window.Open), null, -1, false);

        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += async (_, _) => await _controller.TickAsync();
        timer.Start();

        if (!toTray) _window.Open();
        _ = _controller.RefreshAsync();
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        _prompt?.Withdraw();  // signing out isn't an answer; ask again next time
        base.OnSessionEnding(e);
    }

    void Quit()
    {
        _prompt?.Withdraw();
        _tray?.Dispose();
        _boxes?.Dispose();
        _controller?.Save();
        _controller?.Dispose();
        Shutdown();
    }
}
