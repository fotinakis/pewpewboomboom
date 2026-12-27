using PewPewBoomBoom.Core;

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
        settings = SettingsEditor.SetDeviceEnabled(settings, ChannelId.Game, "b", false);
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

    [Fact]
    public void Missing_names_and_unknown_channels_do_not_stop_the_mixer()
    {
        Directory.CreateDirectory(_folder);
        System.IO.File.WriteAllText(File, """
            {"channels":{"game":{"devices":[{"id":"a"},{"id":"b","name":"B"}]}},
             "pins":{"x.exe":{"channel":"game"},"y.exe":{"name":"Y","channel":99}}}
            """);
        var settings = new JsonSettingsStore(File).Load();
        Assert.Equal([new DeviceEntry("a", "a", "a"), new DeviceEntry("b", "B", "B")], settings[ChannelId.Game].Devices);
        Assert.Equal(new PinnedApp("x.exe", ChannelId.Game), Assert.Single(settings.Pins).Value);

        var audio = new FakeAudioSystem();
        audio.AddDevice("new");
        audio.AddApp(1, "y.exe");
        Assert.Equal(3, new MixerEngine(audio, settings).Reconcile().Channels.Single(c => c.Id == ChannelId.Game).Devices.Count);
    }

    /// <summary>Up to 0.4.0, a device could be switched off, hidden, or both.</summary>
    [Fact]
    public void Device_choices_from_older_versions_carry_over()
    {
        Directory.CreateDirectory(_folder);
        System.IO.File.WriteAllText(File, """
            {"version":1,"channels":{"game":{"volume":1,"devices":[
              {"id":"hidden","name":"H","fullName":"H","enabled":true,"hidden":true},
              {"id":"headset","name":"W","fullName":"W","enabled":true,"hidden":false},
              {"id":"off","name":"O","fullName":"O","enabled":false,"hidden":false},
              {"id":"speakers","name":"S","fullName":"S","enabled":true,"hidden":false},
              {"id":"both","name":"B","fullName":"B","enabled":false,"hidden":true}]}}}
            """);
        var store = new JsonSettingsStore(File);
        var settings = store.Load();
        Assert.Equal(["headset", "speakers"], settings[ChannelId.Game].Devices.Where(d => d.Enabled).Select(d => d.Id));
        Assert.Equal(["hidden", "off", "both"], settings[ChannelId.Game].Devices.Where(d => !d.Enabled).Select(d => d.Id));

        store.Save(settings);
        Assert.DoesNotContain("hidden\":", System.IO.File.ReadAllText(File));
    }

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, true);
        }
    }
}
