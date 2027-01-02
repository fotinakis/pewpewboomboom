using System.Diagnostics.CodeAnalysis;
using System.Net.Http;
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

/// <summary>Wires WPF to <see cref="AppCoordinator"/> and the mixer services.</summary>
[SuppressMessage("Design", "CA1001", Justification = "WPF ends the app through OnExit, which disposes the coordinator.")]
public partial class App : Application
{
    private readonly AppCoordinator _coordinator = new();
    private readonly SetupProgram _setup = SetupProgram.ForThisApp();
    private MainWindow? _window;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var options = LaunchOptions.Parse(e.Args);
        var instance = SingleInstance.TryAcquire(AppIdentity.Current.Id, () => Dispatcher.BeginInvoke(ShowWindow), () => Dispatcher.BeginInvoke(Shutdown));
        if (instance is null)
        {
            if (options.StartedSignal is { } signal)
            {
                SignaledProcess.Confirm(signal);
            }

            Shutdown();
            return;
        }

        _coordinator.Own(instance);
        var log = new ErrorLog(options.LogPath);
        TrayIcon? tray = null;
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
            _coordinator.MarkBroken();
            if (_coordinator.ShouldExitOnUnhandledError(tray is not null, options.StartedSignal))
            {
                // Without a tray icon nobody can see or close the app. When setup is waiting, it brings the old version back.
                Environment.Exit(1);
            }
        };

        var updates = CreateUpdates(e.Args, options, log);
        var headset = _coordinator.Own(new SteelSeriesExtras(new HidHeadsetPortFinder()));
        var bluetooth = _coordinator.Own(new BluetoothExtras(new WindowsBatterySource()));
        var eq = _coordinator.Own(new WindowsEqEngine(onError: log.Write));
        var host = _coordinator.Own(new MixerHost(() => new WindowsAudioSystem(), new JsonSettingsStore(options.SettingsPath), [headset, bluetooth], eq));
        var startup = StartupRegistration.ForThisApp(log.Write);
        if (_setup.IsInstalled)
        {
            startup.Refresh();
        }

        void RequestShutdown() => _ = Dispatcher.BeginInvoke(Shutdown);
        var viewModel = new MainViewModel(
            change => host.Post(engine => engine.Edit(change)),
            startup,
            () => _ = _coordinator.RunUpdateActionAsync(updates.InstallAsync, RequestShutdown, log.Write),
            () => _ = updates.CheckNowAsync(Task.Delay, _coordinator.Closing),
            canCheckForUpdates: _setup.IsInstalled,
            runEqElevation: enable => EqElevation.RunElevatedAsync(enable, _coordinator.Closing),
            refreshEq: () =>
            {
                eq.RefreshInstallStatus();
                host.Post(_ => { });
            },
            isEqInstalled: () => ApoInstaller.InspectStatus().IsReady);
        viewModel.ShowUpdate(updates.Status);
        updates.Changed += status => Dispatcher.BeginInvoke(() => viewModel.ShowUpdate(status));
        _window = new MainWindow(viewModel, new JsonWindowPlaceStore(options.WindowPath, log.Write));
        _window.QuitRequested += Shutdown;
        tray = _coordinator.Own(new TrayIcon(ShowWindow, Shutdown));
        host.Failed += log.Write;
        host.ViewChanged += view => Dispatcher.BeginInvoke(DispatcherPriority.Normal, () =>
        {
            viewModel.Update(view);
            tray.ShowBatteries(view.Batteries);
        });
        host.Start();

        OpenWindow(_window, options);

        // Once Windows has nothing left to do, the window and the tray icon are there.
        Dispatcher.BeginInvoke(() => _ = _coordinator.ProveStartAsync(options, _setup.IsInstalled, SignaledProcess.Confirm, _setup.DropPrevious, log.Write), DispatcherPriority.ApplicationIdle);
        _ = Task.Run(() => _coordinator.RunUpdateActionAsync(token => updates.RunAsync(Task.Delay, token), RequestShutdown, log.Write));
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _coordinator.Dispose();
        base.OnExit(e);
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

    private UpdateFlow CreateUpdates(string[] arguments, LaunchOptions options, ErrorLog log)
    {
        var identity = AppIdentity.Current;
        var http = _coordinator.Own(new HttpClient());
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"{identity.Id}/{ReleaseManifest.Format(identity.Version)}");
        var releaseKey = _coordinator.Own(identity.OpenReleaseKey());
        using var folder = _setup.Folder();
        var updater = new Updater(
            new SignedReleaseSource(http, identity.Releases, identity.Id, releaseKey),
            _setup.IsInstalled ? identity.Version : null,
            folder.Downloads,
            new UpdateStarter(LaunchOptions.WithFullPaths(arguments)),
            _setup.CleanUp);
        return new UpdateFlow(updater, log.Write, options.UpdateFailed);
    }

    private void ShowWindow() => _window?.ShowInFront();
}
