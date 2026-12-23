using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using PewPewBoomBoom.App.ViewModels;

namespace PewPewBoomBoom.App;

/// <summary>The main screen. Closing it leaves the mixer running in the tray.</summary>
public partial class MainWindow : Window
{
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
