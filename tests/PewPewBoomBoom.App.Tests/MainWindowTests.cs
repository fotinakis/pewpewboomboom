using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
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
[Trait("Category", "Integration")]
public class MainWindowTests
{
    private static readonly DeviceView[] Outputs =
    [
        Device("Wireless Headset", inUse: true), Device("Speakers"), Device("TV", enabled: false), Device("USB DAC with a very long name", available: false), Device("Virtual Output", enabled: false),
    ];

    private static ChannelView[] Sample(bool headset) =>
    [
        Channel(ChannelId.Master, headset ? Outputs : [Device("Wireless Headset", available: false), Device("Speakers", inUse: true), Device("TV")], [new AppView("firefox.exe", "Firefox", true, false), new AppView("spotify.exe", "Spotify", true, false)], 0.8),
        Channel(ChannelId.Game, Outputs, [new AppView("steam.exe", "Steam", true, false), new AppView("doom.exe", "DOOM", false, false)], 1),
        Channel(ChannelId.Chat, Outputs, [new AppView("discord.exe", "Discord", true, true)], 0.65, true),
        Channel(ChannelId.Mic, [Device("Wireless Headset", inUse: true), Device("Webcam")], volume: 0),
        Channel(ChannelId.Aux, Outputs, volume: 0.4),
    ];

    internal static void WithWindow(Action<MainWindow, Rig> test, string? picture = null, Action<Rig>? prepare = null) => Sta.Run(() =>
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
                context.DrawRectangle(new VisualBrush(root) { Stretch = Stretch.None, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = bounds }, null, bounds);
            }

            var bitmap = new RenderTargetBitmap((int)bounds.Width * 3 / 2, (int)bounds.Height * 3 / 2, 144, 144, PixelFormats.Pbgra32);
            bitmap.Render(visual);
            var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(bitmap) } };
            using var file = File.Create(System.IO.Path.Combine(folder, name + ".png"));
            encoder.Save(file);
        }
    }

    internal static IEnumerable<T> Find<T>(DependencyObject root) where T : DependencyObject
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

    internal static ProgressBar Dial(Window window) => Named<ProgressBar>(window, "Balance");

    internal static ChannelControl Column(Window window, ChannelViewModel channel) => Find<ChannelControl>(window).First(c => c.DataContext == channel);

    /// <summary>The channel's column, with its list of devices open.</summary>
    internal static ChannelControl Open(Window window, ChannelViewModel channel)
    {
        channel.IsChoosing = true;
        Sta.Settle();
        return Column(window, channel);
    }

    [Fact]
    public void Shows_every_channel_and_the_dial() => WithWindow(
        (window, _) =>
        {
            Assert.All(new[] { "Master", "Game", "Chat", "Mic", "Aux", "Restart app", "80%" }, text => Assert.True(Shows(window, text), text));
            Assert.False(Shows(window, "Routing unavailable"));
            Assert.False(Shows(window, MainWindow.FixedTitle));
            Assert.False(Shows(window, "Virtual Output"));
            Assert.True(Dial(window).IsVisible);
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
        (window, _) => Assert.All(new[] { "Wireless Headset", "Speakers", "Discord" }, text => Assert.True(Shows(window, text), text)),
        "readme",
        rig =>
        {
            rig.Batteries = [new BatteryView("Wireless Headset", 82)];
            rig.Show(
                new BalanceView(true, 0.4),
                true,
                true,
                Channel(ChannelId.Master, [Device("Wireless Headset", inUse: true), Device("Speakers"), Device("TV", enabled: false)], [new AppView("firefox.exe", "Firefox", true, false), new AppView("steam.exe", "Steam", true, false)], 0.65),
                Channel(ChannelId.Game, [Device("Wireless Headset", inUse: true), Device("Speakers"), Device("TV")], [new AppView("doom.exe", "DOOM", true, false)], 0.8),
                Channel(ChannelId.Chat, [Device("Wireless Headset", inUse: true), Device("Speakers"), Device("TV", enabled: false)], [new AppView("discord.exe", "Discord", true, false)], 0.5),
                Channel(ChannelId.Mic, [Device("Wireless Headset", inUse: true), Device("Webcam")], volume: 0.9),
                Channel(ChannelId.Aux, [Device("Speakers", inUse: true), Device("TV"), Device("Wireless Headset", enabled: false)], [new AppView("spotify.exe", "Spotify", true, false)], 0.35));
        });

    [Theory]
    [InlineData(82, "TextBrush")]
    [InlineData(12, "WarningBrush")]
    public void Shows_the_battery_and_warns_when_it_is_low(int percent, string brush) => WithWindow(
        (window, rig) =>
        {
            var level = Find<TextBlock>(window).Single(t => t.IsVisible && t.Text == $"{percent}%");
            Assert.Equal(window.FindResource(brush), level.Foreground);
            var icon = Named<ProgressBar>(window, "Battery");
            Assert.Equal(window.FindResource(brush), icon.Foreground);
            Assert.Equal(percent, icon.Value);
            Assert.False(Shows((DependencyObject)icon.Parent, "Wireless Headset"));
            Assert.Equal("Wireless Headset", ((FrameworkElement)icon.Parent).ToolTip);

            rig.Batteries = [];
            rig.Show();
            Sta.Settle();
            Assert.False(level.IsVisible);
        },
        $"battery-{percent}",
        rig =>
        {
            rig.Batteries = [new BatteryView("Wireless Headset", percent)];
            rig.Show(new BalanceView(true, 0.5), true, true, Sample(headset: true));
        });

    [Fact]
    public void Shows_every_battery() => WithWindow(
        (window, _) =>
        {
            Assert.All(new[] { "82%", "12%" }, level => Assert.Single(Find<TextBlock>(window), t => t.IsVisible && t.Text == level));
            Assert.Equal(window.FindResource("TextBrush"), Find<TextBlock>(window).Single(t => t.Text == "82%").Foreground);
            Assert.Equal(window.FindResource("WarningBrush"), Find<TextBlock>(window).Single(t => t.Text == "12%").Foreground);
        },
        "batteries",
        rig =>
        {
            rig.Batteries = [new BatteryView("Wireless Headset", 82), new BatteryView("Earbuds", 12)];
            rig.Show(new BalanceView(true, 0.5), true, true, Sample(headset: true));
        });

    [Fact]
    public void The_top_row_fits_the_smallest_window() => WithWindow(
        (window, rig) =>
        {
            Resize(window, window.MinWidth, window.MinHeight);
            rig.Main.ShowUpdate(new UpdateStatus(UpdateStage.Failed));
            Sta.Settle();
            Save(window, "battery-crowded");
            var edges = new[] { "Routing unavailable", "Update failed", "100%", "Settings" }
                .Select(text => Find<TextBlock>(window).First(t => t.IsVisible && t.Text == text))
                .Select(t => (Left: t.TranslatePoint(default, window).X, t.ActualWidth, Wanted: t.DesiredSize.Width - t.Margin.Left - t.Margin.Right))
                .ToList();
            Assert.All(edges, e => Assert.True(e.ActualWidth >= e.Wanted - 1));
            Assert.All(edges.Zip(edges.Skip(1)), pair => Assert.True(pair.First.Left + pair.First.ActualWidth <= pair.Second.Left));
        },
        prepare: rig =>
        {
            rig.Batteries = [new BatteryView("A wireless headset with a very long name", 100)];
            rig.Show(null, true, false, Sample(headset: true));
        });

    [Fact]
    public void Shows_the_headset_switched_off() => WithWindow(
        (window, _) => Assert.True(Dial(window).IsVisible),
        "headset-off",
        rig => rig.Show(new BalanceView(false, 0.2), true, false, Sample(headset: false)));

    [Fact]
    public void Works_without_a_dial_or_aux() => WithWindow(
        (window, _) =>
        {
            Assert.False(Dial(window).IsVisible);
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
    });

    [Fact]
    public void A_channel_shows_only_the_device_in_use_until_its_list_is_open() => WithWindow((window, rig) =>
    {
        var game = Column(window, rig.Main.Game);
        Assert.True(Shows(game, "Wireless Headset"));
        Assert.False(Shows(game, "Speakers"));

        game.DeviceButton.IsChecked = true;
        Sta.Settle();
        Save(window, "choosing");
        Assert.All(new[] { "1", "Speakers", "Off", "Add", "Virtual Output" }, text => Assert.True(Shows(game, text), text));

        game.DeviceButton.IsChecked = false;
        Sta.Settle();
        Assert.False(Shows(game, "Speakers"));
    });

    [Fact]
    public void Add_is_there_only_when_a_device_can_be_added() => WithWindow(
        (window, rig) => Assert.False(Shows(Column(window, rig.Main.Mic), "Add")),
        prepare: rig => rig.Main.Mic.IsChoosing = true);

    [Theory]
    [InlineData(900, 660)]
    [InlineData(1160, 720)]
    [InlineData(1700, 1200)]
    public void An_open_list_fits_the_window_and_moves_nothing(double width, double height) => WithWindow(
        (window, rig) =>
        {
            Resize(window, width, height);
            Save(window, $"many-devices-closed-{width}");
            var root = (FrameworkElement)window.Content;
            foreach (var column in Find<ChannelControl>(window))
            {
                var channel = (ChannelViewModel)column.DataContext;
                var slider = Named<Slider>(window, channel.VolumeName);
                var before = Top(slider, window);
                Assert.True(slider.ActualHeight >= 90, $"{slider.ActualHeight}");
                Open(window, channel);
                Save(window, $"many-devices-{channel.Name}-{width}");
                Assert.Equal(before, Top(slider, window));
                Assert.Equal(before, Top(Find<Slider>(window).First(), window), 1.0);

                var menu = column.DeviceMenu.TransformToAncestor(root).TransformBounds(new Rect(column.DeviceMenu.RenderSize));
                Assert.True(menu.Left >= 0 && menu.Right <= root.ActualWidth && menu.Bottom <= root.ActualHeight, $"{channel.Name}: {menu}");
                Assert.True(column.DeviceScroller.ScrollableHeight > 0);
                Assert.True(column.OtherDeviceScroller.ScrollableHeight > 0);
                Assert.All(Find<Grid>(column).Where(g => g.Name == "Device"), row => Assert.Equal(46, row.ActualHeight, 1.0));

                // Nothing covers the list.
                foreach (var corner in new[] { new Point(3, 40), new Point(menu.Width - 3, menu.Height - 40) })
                {
                    var hit = (DependencyObject)root.InputHitTest(menu.TopLeft + (Vector)corner);
                    Assert.True(column.DeviceMenu.IsAncestorOf(hit), channel.Name);
                }

                channel.IsChoosing = false;
            }
        },
        prepare: rig => rig.Show(new BalanceView(true, 0.5), true, true, [.. Channels.All.Select(id => Channel(
            id,
            [Device("USB DAC with a very long name that needs two lines", inUse: true), .. Enumerable.Range(1, 8).Select(i => Device($"Output {i}")), .. Enumerable.Range(1, 20).Select(i => Device($"Other {i}", enabled: false))],
            [.. Enumerable.Range(1, 12).Select(i => new AppView($"{i}.exe", $"App {i}", true, false))]))]));

    [Fact]
    public void Letting_go_of_a_device_uses_it_and_leaves_the_list_open() => WithWindow(
        (window, rig) =>
        {
            Press(Named<Button>(window, "Game: Speakers"));
            Assert.Equal("Wireless Headset", rig.Main.Game.Devices[0].Name);

            Column(window, rig.Main.Game).RaiseEvent(Mouse(UIElement.MouseUpEvent));
            Assert.Equal(["Speakers", "Wireless Headset"], rig.Main.Game.Devices.Select(d => d.Name).Take(2));
            Assert.True(rig.Main.Game.IsChoosing);
            Assert.Equal(1, rig.Edits);
        },
        prepare: rig => rig.Main.Game.IsChoosing = true);

    [Fact]
    public void The_keyboard_uses_a_device_too() => WithWindow(
        (window, rig) =>
        {
            Named<Button>(window, "Game: Speakers").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Assert.Equal("Speakers", rig.Main.Game.Devices[0].Name);
        },
        prepare: rig => rig.Main.Game.IsChoosing = true);

    [Fact]
    public void Devices_can_be_added_and_removed() => WithWindow(
        (window, _) =>
        {
            Assert.NotNull(Named<Button>(window, "Remove Game: Speakers").Command);
            Assert.NotNull(Named<Button>(window, "Add Game: TV").Command);
        },
        prepare: rig => rig.Main.Game.IsChoosing = true);

    [Fact]
    public void Clicking_elsewhere_or_Escape_closes_the_list() => WithWindow((window, rig) =>
    {
        var game = Column(window, rig.Main.Game);
        Open(window, rig.Main.Game);
        game.DeviceMenu.RaiseEvent(Mouse(UIElement.PreviewMouseDownEvent));
        Assert.True(rig.Main.Game.IsChoosing);
        game.AppList.RaiseEvent(Mouse(UIElement.PreviewMouseDownEvent));
        Assert.False(rig.Main.Game.IsChoosing);

        Open(window, rig.Main.Game);
        game.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window), 0, Key.Escape) { RoutedEvent = UIElement.PreviewKeyDownEvent });
        Assert.False(rig.Main.Game.IsChoosing);
    });

    private static MouseButtonEventArgs Mouse(RoutedEvent routed) => new(System.Windows.Input.Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = routed };

    private static void Press(UIElement element) => element.RaiseEvent(Mouse(UIElement.PreviewMouseDownEvent));

    private static void Resize(Window window, double width, double height)
    {
        window.Width = width;
        window.Height = height;
        Sta.Settle();
    }

    private static double Top(FrameworkElement element, Window window) => element.TranslatePoint(default, window).Y;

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
    public void An_update_can_find_the_window() => WithWindow((window, _) => Assert.Equal(MainWindow.FixedTitle, window.Title));

    [Fact]
    public void Can_open_on_the_taskbar_only() => Sta.Run(() =>
    {
        var other = new Window { ShowInTaskbar = false, Width = 200, Height = 100 };
        other.Show();
        other.Activate();
        var window = new MainWindow(new Rig().Main) { ShowInTaskbar = false };
        try
        {
            window.ShowMinimized();
            Sta.Settle();
            Assert.Equal(WindowState.Minimized, window.WindowState);
            Assert.False(window.IsActive);
            Assert.True(other.IsActive);
        }
        finally
        {
            window.Hide();
            other.Close();
        }
    });

    [Fact]
    public void Can_open_behind_other_windows() => WithWindow((window, _) =>
    {
        window.Hide();
        window.ShowBehind();
        Sta.Settle();
        Assert.True(window.IsVisible);
        Assert.Equal(WindowState.Normal, window.WindowState);
        Assert.False(window.IsActive);
    });
}
