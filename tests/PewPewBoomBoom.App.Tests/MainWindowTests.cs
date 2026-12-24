using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using PewPewBoomBoom.App.ViewModels;
using PewPewBoomBoom.Core;
using PewPewBoomBoom.Core.Updates;
using static PewPewBoomBoom.App.Tests.Rig;

namespace PewPewBoomBoom.App.Tests;

/// <summary>
/// Draws the real window off screen. Set PEWPEW_SCREENSHOTS to a folder to keep the pictures.
/// </summary>
public class MainWindowTests
{
    private static readonly DeviceView[] Outputs =
    [
        Device("Wireless Headset", inUse: true), Device("Speakers"), Device("TV", enabled: false), Device("USB DAC with a very long name", available: false), Device("Virtual Output", hidden: true),
    ];

    private static ChannelView[] Sample(bool headset) =>
    [
        Channel(ChannelId.Master, headset ? Outputs : [Device("Wireless Headset", available: false), Device("Speakers", inUse: true), Device("TV")], [new AppView("firefox.exe", "Firefox", true, false), new AppView("spotify.exe", "Spotify", true, false)], 0.8),
        Channel(ChannelId.Game, Outputs, [new AppView("steam.exe", "Steam", true, false), new AppView("doom.exe", "DOOM", false, false)], 1),
        Channel(ChannelId.Chat, Outputs, [new AppView("discord.exe", "Discord", true, true)], 0.65, true),
        Channel(ChannelId.Mic, [Device("Wireless Headset", inUse: true), Device("Webcam")], volume: 0),
        Channel(ChannelId.Aux, Outputs, volume: 0.4),
    ];

    private static void WithWindow(Action<MainWindow, Rig> test, string? picture = null, Action<Rig>? prepare = null) => Sta.Run(() =>
    {
        var rig = new Rig();
        rig.Show(new BalanceView(true, 0.5), true, true, Sample(headset: true));
        prepare?.Invoke(rig);
        var window = new MainWindow(rig.Main) { ShowInTaskbar = false, ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = 0 };
        window.Show();
        try
        {
            Sta.Settle();
            if (picture is not null)
            {
                Save(window, picture);
            }

            test(window, rig);
        }
        finally
        {
            window.Hide();
        }
    });

    internal static void Save(Window window, string name)
    {
        if (Environment.GetEnvironmentVariable("PEWPEW_SCREENSHOTS") is { Length: > 0 } folder)
        {
            var root = (FrameworkElement)window.Content;
            var bounds = new Rect(0, 0, root.ActualWidth + 32, root.ActualHeight + 26);
            var visual = new DrawingVisual();
            using (var context = visual.RenderOpen())
            {
                context.DrawRectangle(window.Background, null, bounds);
                context.DrawRectangle(new VisualBrush(root) { Stretch = Stretch.None }, null, new Rect(16, 10, root.ActualWidth, root.ActualHeight));
            }

            var bitmap = new RenderTargetBitmap((int)bounds.Width * 3 / 2, (int)bounds.Height * 3 / 2, 144, 144, PixelFormats.Pbgra32);
            bitmap.Render(visual);
            var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(bitmap) } };
            using var file = File.Create(System.IO.Path.Combine(folder, name + ".png"));
            encoder.Save(file);
        }
    }

    private static IEnumerable<T> Find<T>(DependencyObject root) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match)
            {
                yield return match;
            }

            foreach (var nested in Find<T>(child))
            {
                yield return nested;
            }
        }
    }

    private static T Named<T>(DependencyObject root, string name) where T : DependencyObject => Find<T>(root).First(e => AutomationProperties.GetName(e) == name);

    private static bool Shows(DependencyObject root, string text) => Find<TextBlock>(root).Any(t => t.IsVisible && t.Text == text);

    [Fact]
    public void Shows_every_channel_and_the_dial() => WithWindow(
        (window, _) =>
        {
            Assert.All(new[] { "Master", "Game", "Chat", "Mic", "Aux", "Balance", "Restart app", "80%" }, text => Assert.True(Shows(window, text), text));
            Assert.False(Shows(window, "Routing unavailable"));
            Assert.False(Shows(window, "Virtual Output"));
        },
        "headset-on");

    [Fact]
    public void Every_channel_marks_the_device_in_use_with_the_same_color() => WithWindow((window, _) =>
    {
        var accent = window.FindResource("AccentBrush");
        Assert.All(Find<ChannelControl>(window), channel =>
            Assert.Single(Find<Rectangle>(channel), r => r.DataContext is DeviceRow && r.Stroke == accent));
    });

    /// <summary>Its picture is the one in the README.</summary>
    [Fact]
    public void Shows_a_typical_setup() => WithWindow(
        (window, _) => Assert.All(new[] { "Wireless Headset", "Speakers", "Webcam", "Discord", "Balance" }, text => Assert.True(Shows(window, text), text)),
        "readme",
        rig => rig.Show(
            new BalanceView(true, 0.4),
            true,
            true,
            Channel(ChannelId.Master, [Device("Wireless Headset", inUse: true), Device("Speakers"), Device("TV", enabled: false)], [new AppView("firefox.exe", "Firefox", true, false), new AppView("steam.exe", "Steam", true, false)], 0.65),
            Channel(ChannelId.Game, [Device("Wireless Headset", inUse: true), Device("Speakers"), Device("TV")], [new AppView("doom.exe", "DOOM", true, false)], 0.8),
            Channel(ChannelId.Chat, [Device("Wireless Headset", inUse: true), Device("Speakers"), Device("TV", enabled: false)], [new AppView("discord.exe", "Discord", true, false)], 0.5),
            Channel(ChannelId.Mic, [Device("Wireless Headset", inUse: true), Device("Webcam")], volume: 0.9),
            Channel(ChannelId.Aux, [Device("Speakers", inUse: true), Device("TV"), Device("Wireless Headset", enabled: false)], [new AppView("spotify.exe", "Spotify", true, false)], 0.35)));

    [Fact]
    public void Shows_the_headset_switched_off() => WithWindow(
        (window, _) => Assert.True(Shows(window, "Balance")),
        "headset-off",
        rig => rig.Show(new BalanceView(false, 0.2), true, false, Sample(headset: false)));

    [Fact]
    public void Works_without_a_dial_or_aux() => WithWindow(
        (window, _) =>
        {
            Assert.False(Shows(window, "Balance"));
            Assert.False(Shows(window, "Aux"));
        },
        "no-dial-no-aux",
        rig => rig.Show(null, false, true, Sample(headset: true)));

    [Fact]
    public void Controls_change_the_settings() => WithWindow((window, rig) =>
    {
        Named<Slider>(window, "Game volume").Value = 35;
        Assert.Equal(0.35, rig.Settings[ChannelId.Game].Volume, 6);

        Named<ToggleButton>(window, "Mute Master").IsChecked = true;
        Assert.True(rig.Settings[ChannelId.Master].Muted);

        Named<ToggleButton>(window, "Game: Speakers").IsChecked = false;
        Assert.False(rig.Main.Game.Devices[1].IsEnabled);
    });

    [Fact]
    public void Show_all_reveals_hidden_devices() => WithWindow(
        (window, _) =>
        {
            Assert.True(Shows(window, "Show less"));
            Assert.True(Shows(window, "Virtual Output"));
        },
        "expanded",
        rig => rig.Main.Game.IsExpanded = true);

    [Fact]
    public void Show_less_stays_where_Show_all_was_with_many_devices() => WithWindow(
        (window, rig) =>
        {
            var game = Find<ChannelControl>(window).First(c => c.DataContext == rig.Main.Game);
            var expander = Find<ToggleButton>(game).First(b => b.Name == "Expander");
            double Position() => expander.TranslatePoint(default, game).Y;
            var scroller = Find<ScrollViewer>(game).First();
            var before = Position();

            expander.IsChecked = true;
            Sta.Settle();
            Assert.True(scroller.ScrollableHeight > 0);
            Assert.Equal(before, Position());

            scroller.ScrollToBottom();
            Sta.Settle();
            Save(window, "many-devices");
            Assert.Equal(before, Position());
            Assert.True(expander.IsVisible);
        },
        prepare: rig => rig.Show(Channel(ChannelId.Game, [.. Outputs, .. Enumerable.Range(1, 10).Select(i => Device($"Hidden {i}", hidden: true))])));

    [Fact]
    public void The_dots_open_the_device_menu() => WithWindow((window, rig) =>
    {
        var button = Named<Button>(window, "Game: Speakers menu");
        button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Sta.Settle();
        var menu = button.ContextMenu!;
        Assert.True(menu.IsOpen);
        Assert.Equal(["Hide device for this channel", "Hide device for all channels"], menu.Items.Cast<MenuItem>().Select(i => i.Header));
        Assert.All(menu.Items.Cast<MenuItem>(), i => Assert.NotNull(i.Command));
        menu.IsOpen = false;
    });

    [Fact]
    public void Closing_only_hides_the_window() => WithWindow((window, _) =>
    {
        window.Close();
        Assert.False(window.IsVisible);
        window.Show();
        Assert.True(window.IsVisible);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_app_menu_offers_Aux_only_while_it_is_shown(bool showAux) => WithWindow(
        (window, _) =>
        {
            var chip = Find<Grid>(window).First(g => g.Name == "Chip");
            chip.ContextMenu!.PlacementTarget = chip;
            chip.ContextMenu.IsOpen = true;
            Sta.Settle();
            string[] expected = showAux ? ["Master", "Game", "Chat", "Aux"] : ["Master", "Game", "Chat"];
            Assert.Equal(expected, chip.ContextMenu.Items.Cast<MenuItem>().Where(i => i.IsVisible).Select(i => i.Header));
            chip.ContextMenu.IsOpen = false;
        },
        prepare: rig => rig.Show(null, showAux, true, Sample(headset: true)));

    [Theory]
    [InlineData(UpdateStage.Checking, "Checking for updates")]
    [InlineData(UpdateStage.UpToDate, "Up to date")]
    [InlineData(UpdateStage.CheckFailed, "Update check failed")]
    public void The_answer_to_a_check_is_shown(UpdateStage stage, string text) => WithWindow((window, rig) =>
    {
        Assert.False(Shows(window, text));
        rig.Main.ShowUpdate(new UpdateStatus(stage));
        Sta.Settle();
        Save(window, $"check-{stage}");
        Assert.True(Shows(window, text));
        Assert.False(Shows(window, "Update"));
    });

    [Fact]
    public void Update_appears_only_when_there_is_one_and_installs_on_a_click() => WithWindow(
        (window, rig) =>
        {
            Assert.False(Shows(window, "Update"));
            rig.Main.ShowUpdate(new UpdateStatus(UpdateStage.Available));
            Sta.Settle();
            Save(window, "update");
            Assert.True(Shows(window, "Update"));
            Assert.Equal(0, rig.Installs);

            var button = Find<Button>(window).First(b => Equals(b.Content, "Update"));
            button.Command.Execute(null);
            Assert.Equal(1, rig.Installs);

            rig.Main.ShowUpdate(new UpdateStatus(UpdateStage.Downloading, 60));
            Sta.Settle();
            Save(window, "update-downloading");
            Assert.False(button.IsEnabled);
            Assert.True(Named<ProgressBar>(window, "Update progress").IsVisible);

            rig.Main.ShowUpdate(new UpdateStatus(UpdateStage.Failed));
            Sta.Settle();
            Save(window, "update-failed");
            Assert.True(button.IsEnabled);
            Assert.True(Shows(window, "Update failed"));
        });

    [Fact]
    public void After_an_update_the_window_only_comes_back_in_front_if_it_was_there() => WithWindow((window, _) =>
    {
        Assert.False(window.IsActive);
        Assert.Equal(WindowStart.Minimized, window.StartAfterUpdate);
        window.Hide();
        Assert.Equal(WindowStart.Tray, window.StartAfterUpdate);

        window.ShowMinimized();
        Sta.Settle();
        Assert.Equal(WindowState.Minimized, window.WindowState);
        Assert.False(window.IsActive);
    });
}
