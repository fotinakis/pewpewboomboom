using PewPewBoomBoom.App.Setup;
using PewPewBoomBoom.Windows.Equalizer;

namespace PewPewBoomBoom.App;

public static class Program
{
    [STAThread]
    public static int Main(string[] arguments)
    {
        var setup = SetupProgram.ForThisApp();
        if ((EqSetup.Run(arguments, EqInstaller.ForThisPc, setup.Log) ?? setup.Run(arguments)) is { } exitCode)
        {
            return exitCode;
        }

        var app = new App();
        app.InitializeComponent();
        return app.Run();
    }
}
