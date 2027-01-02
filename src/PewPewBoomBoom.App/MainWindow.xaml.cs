using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using PewPewBoomBoom.App.ViewModels;
using PewPewBoomBoom.Core;

namespace PewPewBoomBoom.App;

/// <summary>The main screen. Closing it leaves the mixer running in the tray.</summary>
public partial class MainWindow : Window
{
    /// <summary>Stays the same in every version, because an update finds the window of the version before it by this.</summary>
    public const string FixedTitle = "PewPewBoomBoom";

    /// <summary>How long the window must stay put before its place is saved.</summary>
    private static readonly TimeSpan SaveDelay = TimeSpan.FromMilliseconds(250);

    private readonly IWindowPlaceStore? _places;
    private readonly DispatcherTimer _moved;

    /// <summary>Where the user last left the window. Its screen may be missing now.</summary>
    private WindowPlace? _place;

    /// <summary>Where the window opened. Until the user moves it, <see cref="_place"/> stays, so a screen that comes back gets its window back.</summary>
    private WindowPlace? _opened;

    /// <param name="places">Remembers where the window is, or null to leave that to Windows.</param>
    public MainWindow(MainViewModel viewModel, IWindowPlaceStore? places = null)
    {
        InitializeComponent();
        _places = places;
        _place = places?.Load();
        _moved = new DispatcherTimer(DispatcherPriority.Background, Dispatcher) { Interval = SaveDelay };
        _moved.Tick += (_, _) => RememberPlace();
        LocationChanged += (_, _) => NoteMove();
        SizeChanged += (_, _) => NoteMove();
        StateChanged += (_, _) => NoteMove();
        DataContext = viewModel;
        Drags = new DragController((FrameworkElement)Content, DragLayer);
        if (Background is System.Windows.Media.SolidColorBrush background)
        {
            TitleBar.Match(this, background.Color);
        }
    }

    public event Action? QuitRequested;

    public DragController Drags { get; }

    private nint Handle => new WindowInteropHelper(this).EnsureHandle();

    /// <summary>Opens the window for the user to work in.</summary>
    public void ShowInFront()
    {
        if (!IsVisible && PutInPlace())
        {
            WindowState = WindowState.Maximized;
        }

        Show();
        if (WindowState == WindowState.Minimized)
        {
            WindowBounds.Restore(Handle);
        }

        Activate();
    }

    /// <summary>Puts the window on the taskbar and leaves the keyboard with the app in use.</summary>
    public void ShowMinimized()
    {
        var maximized = PutInPlace();
        ShowActivated = false;
        WindowState = WindowState.Minimized;
        Show();
        if (maximized)
        {
            WindowBounds.RestoreMaximized(Handle);
        }

        ShowActivated = true;
    }

    /// <summary>Opens the window without covering or interrupting the app in use.</summary>
    public void ShowBehind()
    {
        var maximized = PutInPlace();
        ShowActivated = false;
        WindowPlacement.PutBehind(Handle);
        Show();
        if (maximized)
        {
            WindowBounds.MaximizeInPlace(this);
        }

        WindowPlacement.PutBehind(Handle);
        ShowActivated = true;
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            if (DataContext is MainViewModel vm)
            {
                if (vm.EqPanel.IsConfirmingElevation)
                {
                    vm.EqPanel.CancelElevation.Execute(null);
                    e.Handled = true;
                    return;
                }

                if (vm.EqPanel.IsOpen)
                {
                    vm.EqPanel.IsOpen = false;
                    e.Handled = true;
                    return;
                }
            }

            if (Drags.IsHolding)
            {
                Drags.Cancel();
                e.Handled = true;
            }
        }

        base.OnPreviewKeyDown(e);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        e.Cancel = true;
        RememberPlace();
        Hide();
    }

    /// <summary>Moves the hidden window to where the user left it, or close to it if that can't be seen now.</summary>
    /// <returns>Whether the window should be maximized there.</returns>
    private bool PutInPlace()
    {
        if (_place is null || WindowState != WindowState.Normal)
        {
            return false;
        }

        // Otherwise WPF centers the window as it shows it.
        WindowStartupLocation = WindowStartupLocation.Manual;
        _opened = WindowFitter.Fit(_place, WindowBounds.Screens());
        WindowBounds.Move(Handle, _opened);
        return _opened.Maximized;
    }

    private void NoteMove()
    {
        if (_places is not null && IsVisible)
        {
            _moved.Stop();
            _moved.Start();
        }
    }

    private void RememberPlace()
    {
        _moved.Stop();
        if (_places is not null && IsVisible && WindowBounds.Read(Handle) is { } place && place != _opened)
        {
            _opened = _place = place;
            _places.Save(place);
        }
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
