using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using PewPewBoomBoom.App.ViewModels;

namespace PewPewBoomBoom.App;

/// <summary>The main screen. Closing it leaves the mixer running in the tray.</summary>
public partial class MainWindow : Window
{
    /// <summary>Stays the same in every version, because an update finds the window of the version before it by this.</summary>
    public const string FixedTitle = "PewPewBoomBoom";

    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        if (Background is System.Windows.Media.SolidColorBrush background)
        {
            TitleBar.Match(this, background.Color);
        }
    }

    public event Action? QuitRequested;

    /// <summary>Puts the window on the taskbar and leaves the keyboard with the app in use.</summary>
    public void ShowMinimized()
    {
        ShowActivated = false;
        WindowState = WindowState.Minimized;
        Show();
        ShowActivated = true;
    }

    /// <summary>Opens the window without covering or interrupting the app in use.</summary>
    public void ShowBehind()
    {
        var handle = new WindowInteropHelper(this).EnsureHandle();
        ShowActivated = false;
        WindowPlacement.PutBehind(handle);
        Show();
        WindowPlacement.PutBehind(handle);
        ShowActivated = true;
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        e.Cancel = true;
        Hide();
    }

    private void OnSettingsClick(object sender, RoutedEventArgs e)
    {
        var button = (Button)sender;
        button.ContextMenu!.DataContext = DataContext;
        button.ContextMenu.PlacementTarget = button;
        button.ContextMenu.Placement = PlacementMode.Bottom;
        button.ContextMenu.IsOpen = true;
    }

    private void OnQuitClick(object sender, RoutedEventArgs e) => QuitRequested?.Invoke();
}
