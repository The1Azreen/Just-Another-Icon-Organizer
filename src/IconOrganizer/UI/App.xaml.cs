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
    FolderBoxes? _folders;
    DesktopClicks? _clicks;
    Launcher? _launcher;
    Release? _release;
    DateTime _lookAt = DateTime.UtcNow.AddSeconds(20);

    /// <summary>Written out because the Main that WPF generates can go missing when a build reuses files from a publish.</summary>
    [STAThread]
    static int Main()
    {
        var app = new App();
        app.InitializeComponent();
        return app.Run();
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args is [Updates.ReplaceOption, _, _, ..])
        {
            Updates.Replace(e.Args);
            Shutdown();
            return;
        }
        var toTray = e.Args.Contains("--tray");
        // "--data <folder>" keeps a separate set of data, for trying things out.
        var at = Array.IndexOf(e.Args, "--data");
        var folder = at >= 0 && at + 1 < e.Args.Length ? e.Args[at + 1] : Store.DefaultFolder;

        Command? command;
        try { command = Command.Parse(e.Args); }
        catch (ArgumentException error)
        {
            Remote.Print($"{error.Message}\n\n{Command.Help}");
            Shutdown(2);
            return;
        }
        if (command?.Name == "help")
        {
            Remote.Print(Command.Help);
            Shutdown();
            return;
        }

        _instance = new Mutex(true, InstanceName, out var first);
        var showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, InstanceName + ".Show");
        if (!first)
        {
            if (command is null) showSignal.Set();  // the running copy opens its window
            else if (Remote.Send(command) is var (ok, text))
            {
                Remote.Print(text);
                Shutdown(ok ? 0 : 1);
                return;
            }
            Shutdown();
            return;
        }
        if (command?.Name == "quit")
        {
            Remote.Print("The app isn't running");
            Shutdown();
            return;
        }
        if (command is not null && command.Name != "launch")
        {
            _ = RunOnceAsync(command, folder);
            return;
        }
        toTray |= command is not null;

        DispatcherUnhandledException += (_, args) =>
        {
            args.Handled = true;
            System.Diagnostics.Trace.WriteLine(args.Exception);
            MessageBox.Show(args.Exception.Message, "Just Another Icon Organizer", MessageBoxButton.OK, MessageBoxImage.Error);
        };

        _controller = new Controller(new Store(folder), startedWithWindows: toTray);
        _controller.ShowHiddenIcons();  // only needed when the app was stopped the hard way
        _window = new MainWindow(_controller);
        _window.CloseRequested += Quit;
        MainWindow = _window;
        _window.LaunchRequested += OpenLauncher;
        _tray = new Tray(_controller, _window.Open, OpenLauncher, Quit, () => _release, () => { _window.Open(); _ = _window.UpdateAsync(); });
        _window.Replaced += Quit;
        _controller.Asked += q =>
        {
            _prompt?.Withdraw();
            _prompt = new SetupPrompt(_controller, q);
            _prompt.Show();
        };
        _controller.QuestionWithdrawn += () => { _prompt?.Withdraw(); _prompt = null; };

        _boxes = new DesktopBoxes(_controller);
        _folders = new FolderBoxes(_controller);
        _controller.Changed += ListenForClicks;
        ListenForClicks();

        ThreadPool.RegisterWaitForSingleObject(showSignal, (_, _) => Dispatcher.BeginInvoke(_window.Open), null, -1, false);

        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += async (_, _) =>
        {
            _window.CheckTheme();
            _ = LookForUpdateAsync();
            await _controller.TickAsync();
        };

        if (!toTray) _window.Open();
        _ = StartAsync(timer, command);
    }

    /// <summary>Only listens to clicks on the desktop when the user has chosen to hide icons that way.</summary>
    void ListenForClicks()
    {
        if (_controller!.Data.DoubleClickHides == _clicks is not null) return;
        _clicks?.Dispose();
        _clicks = null;
        if (!_controller.Data.DoubleClickHides) return;
        _clicks = new DesktopClicks();
        _clicks.DoubleClicked += () => _ = _controller.ToggleIconsAsync();
    }

    async Task StartAsync(DispatcherTimer timer, Command? command)
    {
        await _controller!.RefreshAsync();
        await _controller.ResumeRolledAsync();
        timer.Start();
        if (command is not null) OpenLauncher();
        _ = Task.Delay(TimeSpan.FromSeconds(15)).ContinueWith(_ => { if (_release is null) Updates.ClearDownloads(); });
        _ = Remote.ListenAsync(async c =>
        {
            if (c.Name == "quit")
            {
                _ = Task.Delay(300).ContinueWith(_ => Dispatcher.BeginInvoke(Quit));  // after the answer
                return (true, "Closing");
            }
            if (c.Name != "launch") return await _controller.RunAsync(c);
            OpenLauncher();
            return (true, "");
        });
        if (!_window!.IsVisible) _window.Trim();
    }

    /// <summary>Does one thing for the command line and closes again, because the app wasn't running.</summary>
    async Task RunOnceAsync(Command command, string folder)
    {
        (bool Ok, string Text) result;
        if (command.Name is "page" or "icons" or "tab")
        {
            Remote.Print("This only works while the app is running, because it brings your icons back when it closes");
            Shutdown(1);
            return;
        }
        try
        {
            using var controller = new Controller(new Store(folder), startedWithWindows: false);
            controller.Unpark();  // only needed when the app was stopped the hard way
            await controller.RefreshAsync();
            result = await controller.RunAsync(command);
        }
        catch (Exception e) { result = (false, e.Message); }
        Remote.Print(result.Text);
        Shutdown(result.Ok ? 0 : 1);
    }

    async Task LookForUpdateAsync()
    {
        if (DateTime.UtcNow < _lookAt || !_controller!.Data.CheckUpdates || _release is not null) return;
        _lookAt = DateTime.UtcNow.AddDays(1);
        _release = await Updates.FindAsync();
        if (_release is not null) _window!.ShowRelease(_release);
    }

    void OpenLauncher()
    {
        if (_launcher is not null) { _launcher.Activate(); return; }
        _launcher = new Launcher(_controller!, _window!.RunHotkey);
        _launcher.Closed += (_, _) => _launcher = null;
        _launcher.Show();
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        _prompt?.Withdraw();  // signing out isn't an answer; ask again next time
        _controller?.Unpark();
        _controller?.ShowHiddenIcons();
        base.OnSessionEnding(e);
    }

    void Quit()
    {
        _prompt?.Withdraw();
        _tray?.Dispose();
        _boxes?.Dispose();
        _folders?.Dispose();
        _clicks?.Dispose();
        _controller?.Save();
        _controller?.Dispose();
        Shutdown();
    }
}
