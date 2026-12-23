using System.Diagnostics.CodeAnalysis;
using System.Net.Http;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Threading;
using PewPewBoomBoom.App.ViewModels;
using PewPewBoomBoom.Core;
using PewPewBoomBoom.Core.Updates;
using PewPewBoomBoom.SteelSeries;
using PewPewBoomBoom.Updates;
using PewPewBoomBoom.Windows;
using Velopack;

namespace PewPewBoomBoom.App;

/// <summary>Puts the parts together and owns their lifetime.</summary>
[SuppressMessage("Design", "CA1001", Justification = "WPF ends the app through OnExit, which disposes everything.")]
public partial class App : Application
{
    private readonly CancellationTokenSource _closing = new();
    private SingleInstance? _instance;
    private SteelSeriesExtras? _headset;
    private MixerHost? _host;
    private TrayIcon? _tray;
    private MainWindow? _window;
    private HttpClient? _http;
    private ECDsa? _releaseKey;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _instance = SingleInstance.TryAcquire(AppIdentity.Current.Id, () => Dispatcher.BeginInvoke(ShowWindow));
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
        var startup = StartupRegistration.ForThisApp();
        var updates = CreateUpdates(e.Args, startup, log);
        var viewModel = new MainViewModel(change => _host.Post(engine => engine.Edit(change)), startup, () => _ = InstallUpdateAsync(updates));
        updates.Changed += status => Dispatcher.BeginInvoke(() => viewModel.ShowUpdate(status));
        _window = new MainWindow(viewModel);
        _window.QuitRequested += Shutdown;
        _tray = new TrayIcon(ShowWindow, Shutdown);
        _host.Failed += log.Write;
        _host.ViewChanged += view => Dispatcher.BeginInvoke(DispatcherPriority.Normal, () => viewModel.Update(view));
        _host.Start();

        if (options.Window == WindowStart.Open)
        {
            ShowWindow();
        }
        else if (options.Window == WindowStart.Minimized)
        {
            _window.ShowMinimized();
        }

        _ = Task.Run(() => updates.RunAsync(Task.Delay, _closing.Token));
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _closing.Cancel();
        _tray?.Dispose();
        _host?.Dispose();
        _headset?.Dispose();
        _instance?.Dispose();
        _http?.Dispose();
        _releaseKey?.Dispose();
        base.OnExit(e);
    }

    private UpdateFlow CreateUpdates(string[] arguments, StartupRegistration startup, ErrorLog log)
    {
        var identity = AppIdentity.Current;
        _http = new HttpClient();
        _releaseKey = identity.OpenReleaseKey();
        var manager = new UpdateManager(new SignedReleaseSource(_http, identity.Releases, identity.Id, _releaseKey));
        if (manager.IsInstalled)
        {
            startup.Refresh();
        }

        return new UpdateFlow(new VelopackUpdater(manager, () => Dispatcher.Invoke(() => LaunchOptions.ForRestart(arguments, _window!.StartAfterUpdate))), log.Write);
    }

    private async Task InstallUpdateAsync(UpdateFlow updates)
    {
        if (await updates.InstallAsync(_closing.Token))
        {
            Shutdown();
        }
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
