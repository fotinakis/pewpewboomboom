using System.ComponentModel;
using System.Windows;
using PewPewBoomBoom.Core.Updates;

namespace PewPewBoomBoom.App.Setup;

/// <summary>What a downloaded release shows. It installs on a click, opens the app and goes away.</summary>
public partial class SetupWindow : Window
{
    private readonly Func<SetupResult> _install;
    private bool _installing;

    public SetupWindow(Version version, Func<SetupResult> install)
    {
        InitializeComponent();
        _install = install;
        VersionText.Text = ReleaseManifest.Format(version);
        if (Background is System.Windows.Media.SolidColorBrush background)
        {
            TitleBar.Match(this, background.Color);
        }
    }

    public static string? Describe(SetupResult result) => result switch
    {
        SetupResult.Done => null,
        SetupResult.NewerInstalled => "Newer version installed",
        SetupResult.AppStillRunning => "Quit PewPewBoomBoom first",
        _ => "Install failed",
    };

    protected override void OnClosing(CancelEventArgs e)
    {
        // Closing would end the installation halfway.
        e.Cancel = _installing;
        base.OnClosing(e);
    }

    private async void OnInstall(object sender, RoutedEventArgs e)
    {
        _installing = true;
        InstallButton.IsEnabled = false;
        Message.Visibility = Visibility.Collapsed;
        var problem = Describe(await Task.Run(_install));
        _installing = false;
        if (problem is null)
        {
            Close();
            return;
        }

        Message.Text = problem;
        Message.Visibility = Visibility.Visible;
        InstallButton.IsEnabled = true;
    }
}
