using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Threading;

namespace PewPewBoomBoom.App.Tests;

/// <summary>Runs window tests on one UI thread, with the app's theme loaded.</summary>
internal static class Sta
{
    private static readonly Lazy<Dispatcher> Ui = new(Start);

    public static void Run(Action test)
    {
        ExceptionDispatchInfo? error = null;
        Ui.Value.Invoke(() =>
        {
            try
            {
                test();
            }
            catch (Exception exception)
            {
                error = ExceptionDispatchInfo.Capture(exception);
            }
        });
        error?.Throw();
    }

    /// <summary>Lets bindings and layout catch up.</summary>
    public static void Settle() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

    private static Dispatcher Start()
    {
        var ready = new TaskCompletionSource<Dispatcher>();
        var thread = new Thread(() =>
        {
            _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            Application.Current.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/PewPewBoomBoom;component/Theme.xaml", UriKind.Relative) });
            ready.SetResult(Dispatcher.CurrentDispatcher);
            Dispatcher.Run();
        })
        { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return ready.Task.GetAwaiter().GetResult();
    }
}
