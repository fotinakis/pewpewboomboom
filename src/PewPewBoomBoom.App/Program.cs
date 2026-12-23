using Velopack;

namespace PewPewBoomBoom.App;

public static class Program
{
    [STAThread]
    public static void Main()
    {
        // The installer runs the app with its own arguments and expects it to answer before anything else starts.
        // An update is only installed when the user asks, so one that is already downloaded isn't applied here.
        VelopackApp.Build()
            .SetAutoApplyOnStartup(false)
            .OnBeforeUninstallFastCallback(_ => StartupRegistration.ForThisApp().IsEnabled = false)
            .Run();

        var app = new App();
        app.InitializeComponent();
        app.Run();
    }
}
