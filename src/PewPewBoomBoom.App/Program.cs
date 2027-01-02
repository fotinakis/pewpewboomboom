using PewPewBoomBoom.App.Setup;

namespace PewPewBoomBoom.App;

public static class Program
{
    [STAThread]
    public static int Main(string[] arguments)
    {
        NativeDllSearch.Harden();
        if (EqElevation.TryRunCommand(arguments) is { } eqExit)
        {
            return eqExit;
        }

        if (SetupProgram.ForThisApp().Run(arguments) is { } exitCode)
        {
            return exitCode;
        }

        var app = new App();
        app.InitializeComponent();
        return app.Run();
    }
}
