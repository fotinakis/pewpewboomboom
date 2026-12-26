using PewPewBoomBoom.App.ViewModels;
using PewPewBoomBoom.Core;
using PewPewBoomBoom.Core.Eq;

namespace PewPewBoomBoom.App.Tests;

internal sealed class FakeStartup : IStartupRegistration
{
    public bool IsEnabled { get; set; }
}

/// <summary>A main view model that applies edits to plain settings.</summary>
internal sealed class Rig
{
    public Rig(params ChannelView[] channels)
    {
        Main = new MainViewModel(change =>
        {
            Edits++;
            Settings = change(Settings);
        }, Startup, () => Installs++, () => Checks++, canCheckForUpdates: true, () => EqInstalls++);
        Show(channels);
    }

    public MainViewModel Main { get; }

    public FakeStartup Startup { get; } = new();

    public MixerSettings Settings { get; private set; } = new();

    public int Edits { get; private set; }

    /// <summary>What the next view shows.</summary>
    public IReadOnlyList<BatteryView> Batteries { get; set; } = [];

    public int Installs { get; private set; }

    public int Checks { get; private set; }

    public int EqInstalls { get; private set; }

    public static DeviceView Device(string id, bool enabled = true, bool hidden = false, bool available = true, bool inUse = false) =>
        new(id, id, $"{id} (Full)", enabled, hidden, available, inUse);

    public static ChannelView Channel(ChannelId id, IReadOnlyList<DeviceView>? devices = null, IReadOnlyList<AppView>? apps = null, double volume = 0.5, bool muted = false, EqView? eq = null) =>
        new(id, volume, muted, devices ?? [], apps ?? [], eq);

    public void Show(params ChannelView[] channels) => Show(null, true, true, channels);

    public void Show(BalanceView? balance, bool showAux, bool routing, params ChannelView[] channels) =>
        Main.Update(new MixerView([.. Channels.All.Select(id => channels.FirstOrDefault(c => c.Id == id) ?? Channel(id))], balance, Batteries, showAux, routing));
}
