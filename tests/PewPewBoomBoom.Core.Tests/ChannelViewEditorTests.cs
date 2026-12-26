namespace PewPewBoomBoom.Core.Tests;

public class ChannelViewEditorTests
{
    private static readonly ChannelView Start = new(
        ChannelId.Game,
        0.5,
        false,
        [.. "abc".Select(id => new DeviceView($"{id}", $"{id}", $"{id}", true, true, false))],
        [App("b.exe", "Beta"), App("d.exe", "delta")]);

    private static AppView App(string key, string name) => new(key, name, true, false);

    private static string Apps(ChannelView view) => string.Join(',', view.Apps.Select(a => a.Name));

    [Theory]
    [InlineData("a", "c", "bac")]
    [InlineData("a", null, "bca")]
    [InlineData("c", "a", "cab")]
    [InlineData("a", "a", "abc")]
    [InlineData("missing", "a", "abc")]
    public void Moves_a_device_as_the_settings_will(string device, string? before, string expected)
    {
        var settings = new MixerSettings().With(ChannelId.Game, c => c with { Devices = [.. "abc".Select(id => new DeviceEntry($"{id}", $"{id}", $"{id}"))] });

        Assert.Equal(expected, string.Concat(ChannelViewEditor.MoveDevice(Start, device, before).Devices.Select(d => d.Id)));
        Assert.Equal(expected, string.Concat(SettingsEditor.MoveDevice(settings, ChannelId.Game, device, before)[ChannelId.Game].Devices.Select(d => d.Id)));
    }

    [Theory]
    [InlineData("a", false, "bca")]
    [InlineData("a", true, "abc")]
    [InlineData("missing", false, "abc")]
    public void Enables_a_device_as_the_settings_will(string device, bool enabled, string expected)
    {
        var settings = new MixerSettings().With(ChannelId.Game, c => c with { Devices = [.. "abc".Select(id => new DeviceEntry($"{id}", $"{id}", $"{id}"))] });
        var view = ChannelViewEditor.SetDeviceEnabled(Start, device, enabled);
        var made = SettingsEditor.SetDeviceEnabled(settings, ChannelId.Game, device, enabled)[ChannelId.Game];

        Assert.Equal(expected, string.Concat(view.Devices.Select(d => d.Id)));
        Assert.Equal(expected, string.Concat(made.Devices.Select(d => d.Id)));
        Assert.Equal(made.Devices.Select(d => d.Enabled), view.Devices.Select(d => d.IsEnabled));
    }

    [Fact]
    public void Adds_an_app_in_name_order_once()
    {
        var added = ChannelViewEditor.AddApp(Start, App("c.exe", "Charlie"));

        Assert.Equal("Beta,Charlie,delta", Apps(added));
        Assert.Same(added, ChannelViewEditor.AddApp(added, App("c.exe", "Charlie")));
    }

    [Fact]
    public void Removes_an_app() => Assert.Equal("delta", Apps(ChannelViewEditor.RemoveApp(Start, "b.exe")));
}
