using System.Diagnostics.CodeAnalysis;
using System.Windows;
using System.Windows.Threading;
using PewPewBoomBoom.App.ViewModels;
using PewPewBoomBoom.Core;
using PewPewBoomBoom.SteelSeries;
using PewPewBoomBoom.Windows;

namespace PewPewBoomBoom.App;

/// <summary>Puts the parts together and owns their lifetime.</summary>
[SuppressMessage("Design", "CA1001", Justification = "WPF ends the app through OnExit, which disposes everything.")]
public partial class App : Application
{
    private SingleInstance? _instance;
    private SteelSeriesExtras? _headset;
    private MixerHost? _host;
    private TrayIcon? _tray;
    private MainWindow? _window;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _instance = SingleInstance.TryAcquire("PewPewBoomBoom", () => Dispatcher.BeginInvoke(ShowWindow));
        if (_instance is null)
        {
            Shutdown();
            return;
        }

        var options = LaunchOptions.Parse(e.Args);
        var log = new ErrorLog(options.LogPath);
        DispatcherUnhandledException += (_, args) =>
        {
            log.Write(args.Exception);
            args.Handled = true;
        };

        _headset = new SteelSeriesExtras(new HidHeadsetPortFinder());
        _host = new MixerHost(() => new WindowsAudioSystem(), new JsonSettingsStore(options.SettingsPath), [_headset]);
        var viewModel = new MainViewModel(change => _host.Post(engine => engine.Edit(change)), new StartupRegistration(Environment.ProcessPath!));
        _window = new MainWindow(viewModel);
        _window.QuitRequested += Shutdown;
        _tray = new TrayIcon(ShowWindow, Shutdown);
        _host.Failed += log.Write;
        _host.ViewChanged += view => Dispatcher.BeginInvoke(DispatcherPriority.Normal, () => viewModel.Update(view));
        _host.Start();

        if (!options.StartInTray)
        {
            ShowWindow();
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _tray?.Dispose();
        _host?.Dispose();
        _headset?.Dispose();
        _instance?.Dispose();
        base.OnExit(e);
    }

    private void ShowWindow()
    {
        if (_window is not null)
        {
            _window.Show();
            if (_window.WindowState == WindowState.Minimized)
            {
                _window.WindowState = WindowState.Normal;
            }

            _window.Activate();
        }
    }
}
