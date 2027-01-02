using PewPewBoomBoom.App;
using PewPewBoomBoom.App.ViewModels;
using PewPewBoomBoom.Core;

namespace PewPewBoomBoom.App.Tests;

public class EqPanelViewModelTests
{
    [Fact]
    public void Opens_for_render_channels_and_ignores_mic()
    {
        var settings = new MixerSettings();
        var vm = new EqPanelViewModel(edit => settings = edit(settings));
        var gameEq = EqResolver.Resolve(ChannelId.Game, settings[ChannelId.Game].Eq, []);
        var view = new ChannelEqView(false, false, gameEq.PresetId, gameEq.PresetName, true, "overwatch.exe", "Overwatch", EqTilt.Neutral, gameEq.BaseBands, gameEq.EffectiveBands, 0);

        vm.Open(ChannelId.Mic, view);
        Assert.False(vm.IsOpen);

        vm.Open(ChannelId.Game, view);
        Assert.True(vm.IsOpen);
        Assert.Equal("Game EQ", vm.Title);
        Assert.True(vm.IsGameChannel);
        Assert.True(vm.HasAutoMatchedGame);
        Assert.Equal("Auto: Overwatch", vm.AutoMatchedLabel);
    }

    [Fact]
    public void Edits_presets_per_game_override_tilt_bands_auto_switch_and_reset()
    {
        var settings = new MixerSettings();
        var vm = new EqPanelViewModel(edit => settings = edit(settings));
        var initial = new ChannelEqView(false, false, EqPresets.OffId, "Off", true, "bf6.exe", "Battlefield 6", EqTilt.Neutral, EqPresets.DefaultCustomBands, EqPresets.DefaultCustomBands, 0);
        vm.Open(ChannelId.Game, initial);

        vm.SelectPreset(EqPresets.BattlefieldId);
        Assert.Equal(EqPresets.BattlefieldId, settings[ChannelId.Game].Eq.GamePresets["bf6.exe"]);
        Assert.Equal(EqPresets.OffId, settings[ChannelId.Game].Eq.PresetId);

        vm.AutoSwitchGames = false;
        Assert.False(settings[ChannelId.Game].Eq.AutoSwitchGames);

        vm.BassDb = -2.2; // snaps to -2.0
        Assert.Equal(-2.0, settings[ChannelId.Game].Eq.Tilt.BassDb);
        Assert.Equal("-2 dB", vm.BassText);

        vm.ResetTilt("Bass");
        Assert.Equal(0.0, settings[ChannelId.Game].Eq.Tilt.BassDb);

        var updatedBand = vm.BaseBands[2] with { GainDb = 3.0 };
        vm.UpdateBand(2, updatedBand);
        Assert.Equal(EqPresets.CustomId, settings[ChannelId.Game].Eq.PresetId);
        Assert.Equal(3.0, settings[ChannelId.Game].Eq.CustomBands[2].GainDb);

        vm.Reset.Execute(null);
        Assert.Equal(EqPresets.OffId, settings[ChannelId.Game].Eq.PresetId);
        Assert.True(settings[ChannelId.Game].Eq.Tilt.IsNeutral);
        Assert.True(settings[ChannelId.Game].Eq.CustomBands.IsDefaultOrEmpty);
    }

    [Fact]
    public async Task Elevation_always_requires_pre_uac_confirmation_and_handles_all_outcomes()
    {
        var calls = new List<bool>();
        var refreshed = 0;
        var nextResult = EqElevationResult.Succeeded;

        var vm = new EqPanelViewModel(
            _ => { },
            enable =>
            {
                calls.Add(enable);
                return Task.FromResult(nextResult);
            },
            () => refreshed++,
            () => false);

        // RequestEnableEq only shows confirmation; does not invoke elevation.
        vm.RequestEnableEq.Execute(null);
        Assert.True(vm.IsConfirmingElevation);
        Assert.True(vm.PendingEnable);
        Assert.Empty(calls);

        // Cancel dismisses without invoking elevation.
        vm.CancelElevation.Execute(null);
        Assert.False(vm.IsConfirmingElevation);
        Assert.Empty(calls);

        // Continue runs elevation once and refreshes status.
        vm.RequestEnableEq.Execute(null);
        await vm.ConfirmElevationAsync();
        Assert.Equal([true], calls);
        Assert.True(vm.IsEqInstalled);
        Assert.Equal(1, refreshed);
        Assert.False(vm.ElevationFailed);

        // User cancelling UAC leaves state intact without showing an error.
        nextResult = EqElevationResult.Cancelled;
        vm.RequestDisableEq.Execute(null);
        Assert.True(vm.IsConfirmingElevation);
        Assert.False(vm.PendingEnable);
        await vm.ConfirmElevationAsync();
        Assert.True(vm.IsEqInstalled);
        Assert.False(vm.ElevationFailed);

        // Failed elevation sets ElevationFailed.
        nextResult = EqElevationResult.Failed;
        vm.RequestDisableEq.Execute(null);
        await vm.ConfirmElevationAsync();
        Assert.True(vm.ElevationFailed);

        // Succeeded disable clears IsEqInstalled.
        nextResult = EqElevationResult.Succeeded;
        vm.RequestDisableEq.Execute(null);
        await vm.ConfirmElevationAsync();
        Assert.False(vm.IsEqInstalled);
        Assert.False(vm.ElevationFailed);
        Assert.Equal(2, refreshed);
    }
}
