using PewPewBoomBoom.Core;

namespace PewPewBoomBoom.Tests;

public class GamePresetMatcherTests
{
    [Theory]
    [InlineData("overwatch.exe", null, EqPresets.OverwatchId)]
    [InlineData("game.exe", @"C:\Games\Overwatch\_retail_\game.exe", EqPresets.OverwatchId)]
    [InlineData("bf6.exe", null, EqPresets.BattlefieldId)]
    [InlineData("bf6event.exe", null, EqPresets.BattlefieldId)]
    [InlineData("battlefield6.exe", null, EqPresets.BattlefieldId)]
    [InlineData("bf2042.exe", null, EqPresets.BattlefieldId)]
    [InlineData("bfv.exe", null, EqPresets.BattlefieldId)]
    [InlineData("bf1.exe", null, EqPresets.BattlefieldId)]
    [InlineData("bf4.exe", null, EqPresets.BattlefieldId)]
    [InlineData("trial.exe", @"D:\EA Games\Battlefield 6\trial.exe", EqPresets.BattlefieldId)]
    [InlineData("chrome.exe", @"C:\Program Files\Google\Chrome\chrome.exe", null)]
    public void Matches_known_games_by_executable_or_path(string appKey, string? path, string? expected) =>
        Assert.Equal(expected, GamePresetMatcher.Match(appKey, path));

    [Fact]
    public void Auto_switches_for_game_channel_and_respects_overrides_and_toggle()
    {
        var ow = Build.Session(1, "overwatch.exe", "h");
        var bf = Build.Session(2, "bf6.exe", "h");
        var enabled = new ChannelEqSettings { Enabled = true, PresetId = EqPresets.WarmId };

        var autoOw = EqResolver.Resolve(ChannelId.Game, enabled, [ow]);
        Assert.True(autoOw.IsActive);
        Assert.Equal(EqPresets.OverwatchId, autoOw.PresetId);
        Assert.Equal("overwatch.exe", autoOw.AutoMatchedGameKey);
        Assert.True(autoOw.PreampDb < 0);

        var overrideOw = enabled with { GamePresets = enabled.GamePresets.SetItem("overwatch.exe", EqPresets.ChatId) };
        var overridden = EqResolver.Resolve(ChannelId.Game, overrideOw, [ow]);
        Assert.Equal(EqPresets.ChatId, overridden.PresetId);
        Assert.Equal("overwatch.exe", overridden.AutoMatchedGameKey);

        var disabledAuto = enabled with { AutoSwitchGames = false };
        var fallback = EqResolver.Resolve(ChannelId.Game, disabledAuto, [bf]);
        Assert.Equal(EqPresets.WarmId, fallback.PresetId);
        Assert.Null(fallback.AutoMatchedGameKey);

        // User override still applies even when automatic matching is off.
        var explicitOverride = disabledAuto with { GamePresets = disabledAuto.GamePresets.SetItem("bf6.exe", EqPresets.BattlefieldId) };
        Assert.Equal(EqPresets.BattlefieldId, EqResolver.Resolve(ChannelId.Game, explicitOverride, [bf]).PresetId);

        // Auto-switching does not affect non-Game channels.
        var master = EqResolver.Resolve(ChannelId.Master, enabled, [ow]);
        Assert.Equal(EqPresets.WarmId, master.PresetId);
        Assert.Null(master.AutoMatchedGameKey);
    }

    [Fact]
    public void Layers_tilt_on_top_of_base_preset_and_keeps_mic_inactive()
    {
        var settings = new ChannelEqSettings
        {
            Enabled = true,
            PresetId = EqPresets.OverwatchId,
            Tilt = new EqTilt(BassDb: -1.0, ClarityDb: 1.5),
        };
        var resolved = EqResolver.Resolve(ChannelId.Game, settings, []);
        Assert.Equal(6, resolved.BaseBands.Length);
        Assert.Equal(8, resolved.EffectiveBands.Length);
        Assert.True(resolved.IsActive);
        Assert.True(resolved.PreampDb < 0);

        var mic = EqResolver.Resolve(ChannelId.Mic, settings, []);
        Assert.False(mic.IsActive);
        Assert.Equal(EqPresets.OffId, mic.PresetId);
        Assert.Equal(0.0, mic.PreampDb);
    }

    [Fact]
    public void Empty_custom_bands_fall_back_to_flat_defaults_and_stay_inactive()
    {
        var resolved = EqResolver.Resolve(ChannelId.Aux, new ChannelEqSettings { Enabled = true, PresetId = EqPresets.CustomId }, []);
        Assert.Equal(EqPresets.CustomId, resolved.PresetId);
        Assert.Equal("Custom", resolved.PresetName);
        Assert.Equal(6, resolved.BaseBands.Length);
        Assert.False(resolved.IsActive);
        Assert.Equal(0.0, resolved.PreampDb);
    }
}
