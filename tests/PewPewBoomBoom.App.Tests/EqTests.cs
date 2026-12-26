using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using PewPewBoomBoom.App.Setup;
using PewPewBoomBoom.App.ViewModels;
using PewPewBoomBoom.Core;
using PewPewBoomBoom.Core.Eq;
using PewPewBoomBoom.Windows.Equalizer;
using static PewPewBoomBoom.App.Tests.Rig;

namespace PewPewBoomBoom.App.Tests;

public class EqViewModelTests
{
    private static readonly EqCurve Bass = EqPresets.All[1].Curve;

    private readonly Rig _rig = new(Channel(ChannelId.Game, eq: new EqView(EqSupport.Ready, false, EqCurve.Flat)));

    private EqViewModel Game => _rig.Main.Game.Eq!;

    private void Show(EqView view) => _rig.Show(Channel(ChannelId.Game, eq: view));

    [Fact]
    public void Every_channel_but_the_mic_has_one()
    {
        Assert.False(_rig.Main.Mic.HasEq);
        Assert.Equal(["Master EQ", "Game EQ", "Chat EQ", "Aux EQ"], _rig.Main.Channels.Where(c => c.HasEq).Select(c => c.Eq!.Title));
        Assert.Equal(["31", "62", "125", "250", "500", "1k", "2k", "4k", "8k", "16k"], Game.Bands.Select(b => b.Name));
    }

    [Fact]
    public void Moving_a_band_switches_it_on()
    {
        Game.Bands[2].Gain = 3.4;
        Assert.Equal(new EqSettings(true, EqCurve.Flat.With(2, 3)), _rig.Settings[ChannelId.Game].Eq);
        Assert.Equal(("+3", "0"), (Game.Bands[2].GainText, Game.Bands[1].GainText));
        Assert.True(Game.IsActive);
        Assert.DoesNotContain(Game.Presets, p => p.IsChosen);
        Game.Bands[2].Gain = 3.1;
        Assert.Equal(1, _rig.Edits);
    }

    [Fact]
    public void A_preset_sets_every_band()
    {
        Assert.Equal(["Flat"], Game.Presets.Where(p => p.IsChosen).Select(p => p.Name));
        Game.Presets[1].Choose.Execute(null);
        Assert.Equal(new EqSettings(true, Bass), _rig.Settings[ChannelId.Game].Eq);
        Assert.Equal(Bass.Gains, Game.Bands.Select(b => b.Gain));
        Assert.Equal(["Bass"], Game.Presets.Where(p => p.IsChosen).Select(p => p.Name));
    }

    [Fact]
    public void The_switch_keeps_the_curve()
    {
        Show(new EqView(EqSupport.Ready, true, Bass));
        Game.IsOn = false;
        Assert.False(_rig.Settings[ChannelId.Game].Eq.IsOn);
        Assert.Equal(6, Game.Bands[0].Gain);
        Assert.False(Game.IsActive);
    }

    [Fact]
    public void Older_curves_do_not_make_a_moving_band_jump()
    {
        Game.Bands[0].Gain = 1;
        Game.Bands[0].Gain = 2;
        Show(new EqView(EqSupport.Ready, true, EqCurve.Flat.With(0, 1)));
        Assert.Equal(2, Game.Bands[0].Gain);
        Show(new EqView(EqSupport.Ready, true, EqCurve.Flat.With(0, 2)));
        Show(new EqView(EqSupport.Ready, true, EqCurve.Flat.With(0, 5)));
        Assert.Equal(5, Game.Bands[0].Gain);
    }

    [Theory]
    [InlineData(EqSupport.Ready, true, false, false)]
    [InlineData(EqSupport.NotInstalled, false, true, false)]
    [InlineData(EqSupport.Unavailable, false, false, true)]
    public void Shows_what_the_output_can_do(EqSupport support, bool ready, bool install, bool unavailable)
    {
        Show(new EqView(support, true, Bass));
        Assert.Equal((ready, install, unavailable, ready), (Game.IsReady, Game.NeedsInstall, Game.IsUnavailable, Game.IsActive));
    }
}

public class EqPanelViewModelTests
{
    private readonly Rig _rig = new();

    private EqPanelViewModel Panel => _rig.Main.Eq;

    [Fact]
    public void Shows_one_channel_at_a_time()
    {
        var (game, chat) = (_rig.Main.Game.Eq!, _rig.Main.Chat.Eq!);
        Assert.False(Panel.IsOpen);
        game.IsOpen = true;
        Assert.Same(game, Panel.Shown);
        chat.IsOpen = true;
        Assert.Same(chat, Panel.Shown);
        Assert.False(game.IsOpen);
        chat.IsOpen = false;
        Assert.False(Panel.IsOpen);
    }

    [Fact]
    public void Closes_with_its_channel()
    {
        _rig.Main.Aux.Eq!.IsOpen = true;
        _rig.Main.ShowAux = false;
        Assert.False(Panel.IsOpen);
    }

    [Fact]
    public void Installs_once_at_a_time()
    {
        Panel.Install.Execute(null);
        Assert.Equal(1, _rig.EqInstalls);
        Panel.ShowInstall(EqInstallState.Installing);
        Assert.Equal((false, false), (Panel.CanInstall, Panel.InstallFailed));
        Panel.ShowInstall(EqInstallState.Failed);
        Assert.Equal((true, true), (Panel.CanInstall, Panel.InstallFailed));
        Panel.ShowInstall(EqInstallState.Idle);
        Assert.Equal((true, false), (Panel.CanInstall, Panel.InstallFailed));
    }
}

/// <summary>Draws the panel in the real window.</summary>
public class EqPanelTests
{
    private static void WithPanel(EqSupport support, string picture, Action<MainWindow, Rig> test) => MainWindowTests.WithWindow((window, rig) =>
    {
        Sta.Settle();
        test(window, rig);
    }, picture, rig =>
    {
        rig.Show(new BalanceView(true, 0.5), true, true, [.. MainWindowTests.Sample(headset: true).Select(c => c.Id switch
        {
            ChannelId.Mic => c,
            ChannelId.Game => c with { Eq = new EqView(support, true, EqPresets.All[2].Curve) },
            _ => c with { Eq = new EqView(support, false, EqCurve.Flat) },
        })]);
        rig.Main.Game.Eq!.IsOpen = true;
    });

    private static T Named<T>(DependencyObject root, string name) where T : DependencyObject =>
        MainWindowTests.Find<T>(root).First(e => AutomationProperties.GetName(e) == name);

    [Fact]
    public void The_sliders_change_the_open_channel() => WithPanel(EqSupport.Ready, "eq", (window, rig) =>
    {
        var panel = MainWindowTests.Find<EqPanel>(window).Single();
        Assert.Equal([-6, -4, -2, 0, 1, 2, 4, 4, 2, 0], MainWindowTests.Find<Slider>(panel).Select(s => s.Value));
        Named<Slider>(panel, "1k Hz").Value = -5;
        Assert.Equal(-5, rig.Settings[ChannelId.Game].Eq.Curve.Gains[5]);
        Named<Slider>(panel, "31 Hz").RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, 120) { RoutedEvent = UIElement.PreviewMouseWheelEvent });
        Assert.Equal(-5, rig.Main.Game.Eq!.Bands[0].Gain);
        Named<ToggleButton>(panel, "EQ on").IsChecked = false;
        Assert.False(rig.Settings[ChannelId.Game].Eq.IsOn);
    });

    [Fact]
    public void The_buttons_open_and_close_it() => WithPanel(EqSupport.Ready, "eq-buttons", (window, rig) =>
    {
        var panel = MainWindowTests.Find<EqPanel>(window).Single();
        Assert.DoesNotContain(MainWindowTests.Find<ToggleButton>(window), b => AutomationProperties.GetName(b) == "Mic EQ" && b.IsVisible);
        Named<ToggleButton>(window, "Chat EQ").IsChecked = true;
        Assert.Equal("Chat EQ", rig.Main.Eq.Shown!.Title);
        Assert.False(Named<ToggleButton>(window, "Game EQ").IsChecked);
        Named<ToggleButton>(window, "Chat EQ").IsChecked = false;
        Sta.Settle();
        Assert.False(panel.IsVisible);
    });

    [Fact]
    public void The_buttons_leave_room_for_the_volume_in_a_small_window() => WithPanel(EqSupport.Ready, "eq-wide", (window, _) =>
    {
        window.Width = window.MinWidth;
        Sta.Settle();
        MainWindowTests.Save(window, "eq-small");
        var volume = MainWindowTests.Find<TextBlock>(window).First(t => t.Text == "100%");
        volume.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var button = Named<ToggleButton>(window, "Game EQ");
        Assert.True(volume.TranslatePoint(new Point(volume.DesiredSize.Width, 0), window).X < button.TranslatePoint(default, window).X);
    });

    [Fact]
    public void Offers_to_install() => WithPanel(EqSupport.NotInstalled, "eq-install", (window, rig) =>
    {
        var button = Named<Button>(window, "Install EQ");
        Assert.True(button.IsVisible);
        button.Command.Execute(null);
        Assert.Equal(1, rig.EqInstalls);
        rig.Main.Eq.ShowInstall(EqInstallState.Failed);
        Sta.Settle();
        MainWindowTests.Save(window, "eq-install-failed");
        Assert.Contains(MainWindowTests.Find<TextBlock>(window), t => t is { Text: "Install failed", IsVisible: true });
    });

    [Fact]
    public void Says_when_an_output_cannot_have_it() => WithPanel(EqSupport.Unavailable, "eq-unavailable", (window, _) =>
    {
        Assert.Contains(MainWindowTests.Find<TextBlock>(window), t => t is { Text: "Unavailable", IsVisible: true });
        Assert.False(Named<Button>(window, "Install EQ").IsVisible);
    });
}

public class EqSetupTests
{
    private readonly List<Exception> _failures = [];

    private static EqInstaller Broken() => throw new InvalidOperationException("No.");

    [Fact]
    public void Other_starts_are_not_its_business()
    {
        Assert.Null(EqSetup.Run([], Broken, _failures.Add));
        Assert.Null(EqSetup.Run(["--background"], Broken, _failures.Add));
        Assert.Null(EqSetup.Run(["--remove-eq", "x"], Broken, _failures.Add));
        Assert.Empty(_failures);
    }

    [Theory]
    [InlineData("--install-eq", "x")]
    [InlineData("--remove-eq")]
    public void A_failure_is_logged_and_told(params string[] arguments)
    {
        Assert.Equal(1, EqSetup.Run(arguments, Broken, _failures.Add));
        Assert.Single(_failures);
    }
}
