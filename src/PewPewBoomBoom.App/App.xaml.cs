using System.Diagnostics.CodeAnalysis;
using System.Net.Http;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using PewPewBoomBoom.App.Setup;
using PewPewBoomBoom.App.ViewModels;
using PewPewBoomBoom.Core;
using PewPewBoomBoom.Core.Updates;
using PewPewBoomBoom.SteelSeries;
using PewPewBoomBoom.Updates;
using PewPewBoomBoom.Windows;

namespace PewPewBoomBoom.App;

/// <summary>Puts the parts together and owns their lifetime.</summary>
[SuppressMessage("Design", "CA1001", Justification = "WPF ends the app through OnExit, which disposes everything.")]
public partial class App : Application
{
    /// <summary>How long a new version must run without a problem before the one from before is removed.</summary>
    private static readonly TimeSpan ProofTime = TimeSpan.FromSeconds(10);

    private readonly CancellationTokenSource _closing = new();
    private readonly SetupProgram _setup = SetupProgram.ForThisApp();
    private SingleInstance? _instance;
    private SteelSeriesExtras? _headset;
    private BluetoothExtras? _bluetooth;
    private MixerHost? _host;
    private TrayIcon? _tray;
    private MainWindow? _window;
    private HttpClient? _http;
    private ECDsa? _releaseKey;
    private bool _isBroken;
    private bool _isConfirmed;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var options = LaunchOptions.Parse(e.Args);
        _instance = SingleInstance.TryAcquire(AppIdentity.Current.Id, () => Dispatcher.BeginInvoke(ShowWindow), () => Dispatcher.BeginInvoke(Shutdown));
        if (_instance is null)
        {
            ConfirmStart(options);
            Shutdown();
            return;
        }

        var log = new ErrorLog(options.LogPath);
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception exception)
            {
                log.Write(exception);
            }
        };
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            log.Write(args.Exception);
            args.SetObserved();
        };
        DispatcherUnhandledException += (_, args) =>
        {
            log.Write(args.Exception);
            args.Handled = true;
            _isBroken = true;
            if (_tray is null || (options.StartedSignal is not null && !_isConfirmed))
            {
                // Without a tray icon nobody can see or close the app. When setup is waiting, it brings the old version back.
                Environment.Exit(1);
            }
        };

        _headset = new SteelSeriesExtras(new HidHeadsetPortFinder());
        _bluetooth = new BluetoothExtras(new WindowsBatterySource());
        _host = new MixerHost(() => new WindowsAudioSystem(), new JsonSettingsStore(options.SettingsPath), [_headset, _bluetooth]);
        var startup = StartupRegistration.ForThisApp(log.Write);
        if (_setup.IsInstalled)
        {
            startup.Refresh();
        }

        var updates = CreateUpdates(e.Args, options, log);
        var viewModel = new MainViewModel(
            change => _host.Post(engine => engine.Edit(change)),
            startup,
            () => _ = RunUpdateActionAsync(() => updates.InstallAsync(_closing.Token), log),
            () => _ = updates.CheckNowAsync(Task.Delay, _closing.Token),
            canCheckForUpdates: _setup.IsInstalled);
        viewModel.ShowUpdate(updates.Status);
        updates.Changed += status => Dispatcher.BeginInvoke(() => viewModel.ShowUpdate(status));
        _window = new MainWindow(viewModel, new JsonWindowPlaceStore(options.WindowPath, log.Write));
        _window.QuitRequested += Shutdown;
        _tray = new TrayIcon(ShowWindow, Shutdown);
        _host.Failed += log.Write;
        _host.ViewChanged += view => Dispatcher.BeginInvoke(DispatcherPriority.Normal, () =>
        {
            viewModel.Update(view);
            _tray.ShowBatteries(view.Batteries);
        });
        _host.Start();

        OpenWindow(_window, options);

        // Once Windows has nothing left to do, the window and the tray icon are there.
        Dispatcher.BeginInvoke(() => _ = ProveStartAsync(options, log), DispatcherPriority.ApplicationIdle);
        _ = Task.Run(() => RunUpdateActionAsync(() => updates.RunAsync(Task.Delay, _closing.Token), log));
    }

    private static void OpenWindow(MainWindow window, LaunchOptions options)
    {
        switch (options.WindowFor(WindowPlacement.Front, WindowPlacement.IsFullScreenInUse))
        {
            case WindowStart.Open:
                window.ShowInFront();
                var handle = new WindowInteropHelper(window).Handle;
                if (options.FrontAfter is not null && WindowPlacement.Front != handle)
                {
                    WindowPlacement.Raise(handle);
                }

                break;
            case WindowStart.Behind:
                window.ShowBehind();
                break;
            case WindowStart.Minimized:
                window.ShowMinimized();
                break;
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _closing.Cancel();
        _tray?.Dispose();
        _host?.Dispose();
        _headset?.Dispose();
        _bluetooth?.Dispose();
        _instance?.Dispose();
        _http?.Dispose();
        _releaseKey?.Dispose();
        _closing.Dispose();
        base.OnExit(e);
    }

    private async Task ProveStartAsync(LaunchOptions options, ErrorLog log)
    {
        try
        {
            ConfirmStart(options);
            _isConfirmed = true;
            if (_setup.IsInstalled)
            {
                await Task.Delay(ProofTime, _closing.Token);
                if (!_isBroken)
                {
                    await Task.Run(_setup.DropPrevious);
                }
            }
        }
        catch (OperationCanceledException) when (_closing.IsCancellationRequested)
        {
            // Closing during startup confirmation.
        }
        catch (Exception exception)
        {
            log.Write(exception);
        }
    }

    private static void ConfirmStart(LaunchOptions options)
    {
        if (options.StartedSignal is { } signal)
        {
            SignaledProcess.Confirm(signal);
        }
    }

    private UpdateFlow CreateUpdates(string[] arguments, LaunchOptions options, ErrorLog log)
    {
        var identity = AppIdentity.Current;
        _http = new HttpClient();
        _http.DefaultRequestHeaders.UserAgent.ParseAdd($"{identity.Id}/{ReleaseManifest.Format(identity.Version)}");
        _releaseKey = identity.OpenReleaseKey();
        using var folder = _setup.Folder();
        var updater = new Updater(
            new SignedReleaseSource(_http, identity.Releases, identity.Id, _releaseKey),
            _setup.IsInstalled ? identity.Version : null,
            folder.Downloads,
            new UpdateStarter(LaunchOptions.WithFullPaths(arguments)),
            _setup.CleanUp);
        return new UpdateFlow(updater, log.Write, options.UpdateFailed);
    }

    private async Task RunUpdateActionAsync(Func<Task<bool>> action, ErrorLog log)
    {
        try
        {
            if (await action())
            {
                _ = Dispatcher.BeginInvoke(Shutdown);
            }
        }
        catch (OperationCanceledException) when (_closing.IsCancellationRequested)
        {
            // Closing while updating.
        }
        catch (Exception exception)
        {
            log.Write(exception);
        }
    }

    private void ShowWindow() => _window?.ShowInFront();
}
