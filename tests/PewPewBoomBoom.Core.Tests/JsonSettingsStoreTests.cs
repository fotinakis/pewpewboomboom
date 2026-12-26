using PewPewBoomBoom.Core;
using PewPewBoomBoom.Core.Eq;

namespace PewPewBoomBoom.Tests;

public sealed class JsonSettingsStoreTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "ppbb-" + Guid.NewGuid().ToString("N"));

    private string File => Path.Combine(_folder, "settings.json");

    [Fact]
    public void Missing_file_gives_defaults() => Assert.Equal(1, new JsonSettingsStore(File).Load()[ChannelId.Game].Volume);

    [Fact]
    public void Everything_survives_a_round_trip()
    {
        var settings = SettingsEditor.PinApp(Build.Settings((ChannelId.Game, ["b", "a"])), "x.exe", "X", ChannelId.Chat);
        settings = SettingsEditor.PinApp(settings, "m.exe", "M", ChannelId.Master);
        settings = SettingsEditor.SetDeviceHidden(SettingsEditor.SetDeviceEnabled(settings, ChannelId.Game, "b", false), ChannelId.Game, "a", true);
        settings = SettingsEditor.SetShowAux(SettingsEditor.SetMuted(SettingsEditor.SetVolume(settings, ChannelId.Mic, 0.25), ChannelId.Aux, true), false);
        var store = new JsonSettingsStore(File);
        store.Save(settings);
        store.Save(settings);
        var loaded = store.Load();

        Assert.Equal(settings[ChannelId.Game].Devices, loaded[ChannelId.Game].Devices);
        Assert.Equal(settings.Pins, loaded.Pins);
        Assert.Equal(0.25, loaded[ChannelId.Mic].Volume);
        Assert.True(loaded[ChannelId.Aux].Muted);
        Assert.True(loaded.LevelsInitialized);
        Assert.False(loaded.ShowAux);
        Assert.Single(Directory.GetFiles(_folder));
    }

    [Fact]
    public void Curves_survive_a_round_trip()
    {
        var store = new JsonSettingsStore(File);
        var settings = SettingsEditor.SetEqGain(new MixerSettings(), ChannelId.Game, 2, -4);
        store.Save(SettingsEditor.SetEqOn(settings, ChannelId.Game, false));
        Assert.Equal(new EqSettings(false, EqCurve.Flat.With(2, -4)), store.Load()[ChannelId.Game].Eq);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("""{"isOn":true}""")]
    [InlineData("""{"isOn":true,"curve":null}""")]
    [InlineData("""{"isOn":false,"curve":[]}""")]
    public void Gaps_in_the_equalizer_are_repaired(string eq)
    {
        Directory.CreateDirectory(_folder);
        System.IO.File.WriteAllText(File, """{"channels":{"game":{"eq":EQ},"chat":{}}}""".Replace("EQ", eq, StringComparison.Ordinal));
        var settings = new JsonSettingsStore(File).Load();
        Assert.Equal(EqSettings.Off, settings[ChannelId.Game].Eq);
        Assert.Equal(EqSettings.Off, settings[ChannelId.Chat].Eq);
    }

    [Fact]
    public void Damaged_file_is_set_aside()
    {
        Directory.CreateDirectory(_folder);
        System.IO.File.WriteAllText(File, "{ not json");
        Assert.Empty(new JsonSettingsStore(File).Load().Pins);
        Assert.Equal("{ not json", System.IO.File.ReadAllText(File + ".bad"));
    }

    [Fact]
    public void Gaps_and_bad_values_are_repaired()
    {
        Directory.CreateDirectory(_folder);
        System.IO.File.WriteAllText(File, """
            {"channels":{"game":{"volume":9,"devices":[{"id":"a","name":"A","fullName":"A"},null,{"id":"a","name":"A","fullName":"A"}]},"chat":null},
             "pins":{"x.exe":{"name":"X","channel":"mic"},"y.exe":null,"z.exe":{"name":"Z","channel":"game"}}}
            """);
        var settings = new JsonSettingsStore(File).Load();
        Assert.Equal(1, settings[ChannelId.Game].Volume);
        Assert.Single(settings[ChannelId.Game].Devices);
        Assert.Empty(settings[ChannelId.Aux].Devices);
        Assert.Equal(["z.exe"], settings.Pins.Keys);
    }

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, true);
        }
    }
}
