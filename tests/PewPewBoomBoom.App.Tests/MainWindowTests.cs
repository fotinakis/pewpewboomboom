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
public class MainWindowTests
{
    private static readonly DeviceView[] Outputs =
    [
        Device("Wireless Headset", inUse: true), Device("Speakers"), Device("TV", enabled: false), Device("USB DAC with a very long name", available: false), Device("Virtual Output", hidden: true),
    ];

    internal static ChannelView[] Sample(bool headset) =>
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

    [Fact]
    public void Shows_every_channel_and_the_dial() => WithWindow(
        (window, _) =>
        {
            Assert.All(new[] { "Master", "Game", "Chat", "Mic", "Aux", "Balance", "Restart app", "80%" }, text => Assert.True(Shows(window, text), text));
            Assert.False(Shows(window, "Routing unavailable"));
            Assert.False(Shows(window, MainWindow.FixedTitle));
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

    [Theory]
    [InlineData(900, 740)]
    [InlineData(1160, 900)]
    [InlineData(1700, 1200)]
    public void Devices_and_Show_less_stay_in_place_while_the_hidden_ones_scroll(double width, double height) => WithWindow(
        (window, rig) =>
        {
            Resize(window, width, height);
            var game = Find<ChannelControl>(window).First(c => c.DataContext == rig.Main.Game);
            var expander = Find<ToggleButton>(game).First(b => b.Name == "Expander");
            var scroller = game.HiddenDeviceScroller;
            var sliderBefore = Top(Named<Slider>(window, "Game volume"), window);

            expander.IsChecked = true;
            Sta.Settle();
            Assert.True(scroller.ScrollableHeight > 0);
            var position = Top(expander, window);
            var rows = Find<Grid>(game.DeviceList).Where(g => g.Name == "Device").ToList();
            var places = rows.Select(r => Top(r, window)).ToList();
            Assert.Equal(4, rows.Count);
            if (height >= 900)
            {
                Assert.Equal(0, game.DeviceScroller.ScrollableHeight);
            }

            AssertTidy(window);

            scroller.ScrollToBottom();
            Sta.Settle();
            Save(window, $"many-devices-{width}");
            Assert.Equal(scroller.ScrollableHeight, scroller.VerticalOffset);
            Assert.Equal(position, Top(expander, window));
            Assert.Equal(places, rows.Select(r => Top(r, window)));
            Assert.True(expander.IsVisible);

            expander.IsChecked = false;
            Sta.Settle();
            Assert.Equal(sliderBefore, Top(Named<Slider>(window, "Game volume"), window), 1.0);
        },
        prepare: rig => rig.Show(Channel(ChannelId.Game, [.. Outputs, .. Enumerable.Range(1, 20).Select(i => Device($"Hidden {i}", hidden: true))])));

    [Fact]
    public void The_wheel_reaches_the_hidden_devices_from_anywhere_in_the_lists() => WithWindow(
        (window, rig) =>
        {
            var game = Find<ChannelControl>(window).First(c => c.DataContext == rig.Main.Game);
            var (top, hidden) = (game.DeviceScroller, game.HiddenDeviceScroller);
            rig.Main.Game.IsExpanded = true;
            Sta.Settle();
            Assert.Equal(0, top.ScrollableHeight);

            Wheel(game.DeviceList, -120);
            var first = hidden.VerticalOffset;
            Assert.True(first > 0);
            Wheel(game.HiddenDeviceList, -120);
            Assert.Equal(first * 2, hidden.VerticalOffset, 1.0);
            Wheel(game.DeviceList, 120);
            Assert.Equal(first, hidden.VerticalOffset, 1.0);

            // A list that can scroll keeps the wheel until its end.
            Resize(window, 900, 740);
            hidden.ScrollToTop();
            Sta.Settle();
            Assert.True(top.ScrollableHeight > 0);
            Wheel(game.DeviceList, -120);
            Assert.True(top.VerticalOffset > 0);
            Assert.Equal(0, hidden.VerticalOffset);
            top.ScrollToBottom();
            Sta.Settle();
            Wheel(game.DeviceList, -120);
            Assert.True(hidden.VerticalOffset > 0);
        },
        prepare: rig => rig.Show(Channel(ChannelId.Game, [.. Outputs, .. Enumerable.Range(1, 20).Select(i => Device($"Hidden {i}", hidden: true))])));

    /// <summary>Turns the wheel over a list, as Windows reports it: first the preview, then the event itself.</summary>
    private static void Wheel(UIElement over, int delta)
    {
        var preview = new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, delta) { RoutedEvent = UIElement.PreviewMouseWheelEvent };
        over.RaiseEvent(preview);
        if (!preview.Handled)
        {
            over.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, delta) { RoutedEvent = UIElement.MouseWheelEvent });
        }

        Sta.Settle();
    }

    [Theory]
    [InlineData(900, 740)]
    [InlineData(1160, 900)]
    [InlineData(1700, 1200)]
    public void Short_device_lists_leave_no_gap(double width, double height) => WithWindow(
        (window, _) =>
        {
            Resize(window, width, height);
            Save(window, $"few-devices-{width}");
            AssertTidy(window);
            foreach (var channel in Find<ChannelControl>(window))
            {
                var slider = Find<Slider>(channel).First();
                Assert.InRange(Top(slider, window) - Bottom(Find<ToggleButton>(channel).First(b => b.Name == "Expander"), window), 0, 20);
            }
        },
        prepare: rig => rig.Show(null, true, true, [.. Channels.All.Select(id => Channel(id, [Device("USB DAC with a very long name", available: false), Device("Speakers", inUse: true), Device("TV", hidden: true)]))]));

    [Fact]
    public void An_open_long_list_shrinks_with_the_window() => WithWindow(
        (window, rig) =>
        {
            Resize(window, 1700, 1200);
            rig.Main.Game.IsExpanded = true;
            Sta.Settle();
            Resize(window, 900, 740);
            AssertTidy(window);
        },
        prepare: rig => rig.Show(Channel(ChannelId.Game, [.. Outputs, .. Enumerable.Range(1, 20).Select(i => Device($"Hidden {i}", hidden: true))])));

    [Fact]
    public void A_hidden_Aux_with_many_devices_leaves_no_gap() => WithWindow(
        (window, rig) =>
        {
            double Slider() => Top(Named<Slider>(window, "Master volume"), window);
            var before = Slider();
            rig.Main.ShowAux = false;
            Sta.Settle();
            Assert.True(Slider() < before - 100);
            AssertTidy(window);
        },
        prepare: rig => rig.Show(null, true, true, Channel(ChannelId.Master, [Device("Speakers", inUse: true)]), Channel(ChannelId.Aux, [.. Enumerable.Range(1, 6).Select(i => Device($"Output {i}"))])));

    private static void Resize(Window window, double width, double height)
    {
        window.Width = width;
        window.Height = height;
        Sta.Settle();
    }

    private static double Top(FrameworkElement element, Window window) => element.TranslatePoint(default, window).Y;

    private static double Bottom(FrameworkElement element, Window window) => Top(element, window) + element.ActualHeight;

    /// <summary>Sliders line up and stay usable, rows are equally tall, and Show all follows its list.</summary>
    private static void AssertTidy(Window window)
    {
        var channels = Find<ChannelControl>(window).Where(c => c.IsVisible).ToList();
        var sliders = channels.Select(c => Find<Slider>(c).First()).ToList();
        Assert.All(sliders, s => Assert.Equal(Top(sliders[0], window), Top(s, window), 1.0));
        Assert.All(sliders, s => Assert.True(s.ActualHeight >= 90, $"{s.ActualHeight}"));
        Assert.All(channels.SelectMany(Find<Grid>).Where(g => g.Name == "Device"), row => Assert.Equal(46, row.ActualHeight, 1.0));
        Assert.All(channels, channel =>
        {
            var scroller = channel.HiddenDeviceScroller.IsVisible ? channel.HiddenDeviceScroller : channel.DeviceScroller;
            var expander = Find<ToggleButton>(channel).First(b => b.Name == "Expander");
            if (expander.IsVisible)
            {
                Assert.Equal(Bottom(scroller, window), Top(expander, window), 1.0);
                Assert.True(Bottom(expander, window) <= Top(Find<Slider>(channel).First(), window));
            }

            Assert.True(Bottom(channel, window) <= window.ActualHeight);
        });
    }

    [Fact]
    public void The_dots_open_the_device_menu() => WithWindow((window, rig) =>
    {
        var button = Named<Button>(window, "Game: Speakers menu");
        button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Sta.Settle();
        var menu = button.ContextMenu!;
        Assert.True(menu.IsOpen);
        Assert.Equal(["Disable device for this channel", "Disable device for all channels"], menu.Items.Cast<MenuItem>().Select(i => i.Header));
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
    public void An_update_can_find_the_window() => WithWindow((window, _) => Assert.Equal(MainWindow.FixedTitle, window.Title));

    [Fact]
    public void Can_open_on_the_taskbar_only() => WithWindow((window, _) =>
    {
        window.Hide();
        window.ShowMinimized();
        Sta.Settle();
        Assert.Equal(WindowState.Minimized, window.WindowState);
        Assert.False(window.IsActive);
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
