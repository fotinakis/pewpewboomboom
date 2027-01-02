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

    [Fact]
    public void Minimal_and_current_schema_files_round_trip_with_expected_defaults()
    {
        Directory.CreateDirectory(_folder);
        System.IO.File.WriteAllText(File, "{}");
        var store = new JsonSettingsStore(File);
        var defaults = store.Load();
        Assert.Equal(1, defaults.Version);
        Assert.True(defaults.ShowAux);
        Assert.False(defaults.LevelsInitialized);
        Assert.All(Channels.All, id => Assert.Equal(1, defaults[id].Volume));
        Assert.Empty(defaults.Pins);

        const string Snapshot = """
            {
              "version": 1,
              "showAux": false,
              "levelsInitialized": true,
              "channels": {
                "master": {
                  "volume": 0.8,
                  "muted": false,
                  "devices": [
                    { "id": "dev-1", "name": "Headphones", "fullName": "Headphones (Headset)", "enabled": true }
                  ]
                },
                "game": { "volume": 0.6, "muted": true, "devices": [] },
                "chat": { "volume": 1, "muted": false, "devices": [] },
                "mic": { "volume": 0.5, "muted": false, "devices": [] },
                "aux": { "volume": 0.4, "muted": false, "devices": [] }
              },
              "pins": {
                "discord.exe": { "name": "Discord", "channel": "chat" }
              }
            }
            """;
        System.IO.File.WriteAllText(File, Snapshot);
        var loaded = store.Load();
        Assert.False(loaded.ShowAux);
        Assert.True(loaded.LevelsInitialized);
        Assert.Equal(0.8, loaded[ChannelId.Master].Volume);
        Assert.True(loaded[ChannelId.Game].Muted);
        Assert.Equal(new PinnedApp("Discord", ChannelId.Chat), loaded.Pins["discord.exe"]);
        Assert.Equal(new DeviceEntry("dev-1", "Headphones", "Headphones (Headset)", Enabled: true), Assert.Single(loaded[ChannelId.Master].Devices));

        store.Save(loaded);
        var saved = System.IO.File.ReadAllText(File);
        Assert.Contains("\"showAux\": false", saved, StringComparison.Ordinal);
        Assert.Contains("\"levelsInitialized\": true", saved, StringComparison.Ordinal);
        Assert.Contains("\"discord.exe\"", saved, StringComparison.Ordinal);
        Assert.DoesNotContain("\"hidden\"", saved, StringComparison.Ordinal);
        Assert.DoesNotContain("\"eq\"", saved, StringComparison.Ordinal);
    }

    [Fact]
    public void Eq_settings_round_trip_and_mic_eq_is_ignored()
    {
        var settings = new MixerSettings();
        settings = SettingsEditor.SetEqPreset(settings, ChannelId.Game, EqPresets.OverwatchId);
        settings = SettingsEditor.SetEqPreset(settings, ChannelId.Game, EqPresets.BattlefieldId, forGameAppKey: "bf6.exe");
        settings = SettingsEditor.SetEqTilt(settings, ChannelId.Game, new EqTilt(-1.5, 2.0, -0.5));
        settings = SettingsEditor.SetEqAutoSwitchGames(settings, false);
        settings = SettingsEditor.SetEqBands(settings, ChannelId.Aux, [new EqBand(EqFilterType.Peaking, 1200, 3.0, 1.5)]);

        var store = new JsonSettingsStore(File);
        store.Save(settings);
        var loaded = store.Load();

        Assert.True(loaded[ChannelId.Game].Eq.Enabled);
        Assert.Equal(EqPresets.OverwatchId, loaded[ChannelId.Game].Eq.PresetId);
        Assert.False(loaded[ChannelId.Game].Eq.AutoSwitchGames);
        Assert.Equal(new EqTilt(-1.5, 2.0, -0.5), loaded[ChannelId.Game].Eq.Tilt);
        Assert.Equal(EqPresets.BattlefieldId, loaded[ChannelId.Game].Eq.GamePresets["bf6.exe"]);
        Assert.Equal(EqPresets.CustomId, loaded[ChannelId.Aux].Eq.PresetId);
        Assert.Equal([new EqBand(EqFilterType.Peaking, 1200, 3.0, 1.5)], loaded[ChannelId.Aux].Eq.CustomBands.AsEnumerable());
        Assert.Equal(ChannelEqSettings.Off, loaded[ChannelId.Mic].Eq);

        var raw = System.IO.File.ReadAllText(File);
        Assert.DoesNotContain("\"eq\": null", raw, StringComparison.Ordinal);

        System.IO.File.WriteAllText(File, """
            {"channels":{
              "mic":{"eq":{"enabled":true,"presetId":"overwatch"}},
              "game":{"eq":{"enabled":true,"presetId":"custom","tilt":{"bassDb":99,"clarityDb":-99},"customBands":[{"type":99,"frequencyHz":5,"gainDb":40,"q":0.01}],"gamePresets":{"":"","bf6.exe":"battlefield"}}}}}
            """);
        var repaired = store.Load();
        Assert.Equal(ChannelEqSettings.Off, repaired[ChannelId.Mic].Eq);
        Assert.Equal(new EqTilt(EqTilt.MaxDb, EqTilt.MinDb, 0), repaired[ChannelId.Game].Eq.Tilt);
        Assert.Equal(new EqBand(EqFilterType.Peaking, EqBand.MinFrequencyHz, EqBand.MaxGainDb, EqBand.MinQ), Assert.Single(repaired[ChannelId.Game].Eq.CustomBands));
        Assert.Equal(EqPresets.BattlefieldId, Assert.Single(repaired[ChannelId.Game].Eq.GamePresets).Value);
    }

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, true);
        }
    }
}
