using PewPewBoomBoom.Core;

namespace PewPewBoomBoom.Tests;

public class EqPresetsTests
{
    [Fact]
    public void Built_in_presets_are_unique_and_within_band_limits()
    {
        Assert.Contains(EqPresets.Off, EqPresets.All);
        Assert.Contains(EqPresets.Overwatch, EqPresets.All);
        Assert.Contains(EqPresets.Battlefield, EqPresets.All);
        Assert.Contains(EqPresets.Chat, EqPresets.All);
        Assert.Contains(EqPresets.Warm, EqPresets.All);
        Assert.Equal(EqPresets.All.Length, EqPresets.All.Select(p => p.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count());

        foreach (var preset in EqPresets.All)
        {
            Assert.Equal(6, preset.Bands.Length);
            Assert.All(preset.Bands, b => Assert.Equal(b, b.Clamp()));
            Assert.Equal(preset, EqPresets.Find(preset.Id.ToUpperInvariant()));
        }

        Assert.Null(EqPresets.Find("missing"));
        Assert.Null(EqPresets.Find(null));
    }

    [Fact]
    public void Off_is_flat_and_shooter_presets_cut_low_end_and_lift_presence()
    {
        Assert.All(EqPresets.Off.Bands, b => Assert.Equal(0, b.GainDb));

        foreach (var preset in new[] { EqPresets.Overwatch, EqPresets.Battlefield })
        {
            var lowEndDb = BiquadMath.TotalResponseDb(preset.Bands, 0, 70, 48000);
            var presenceDb = BiquadMath.TotalResponseDb(preset.Bands, 0, 2600, 48000);
            Assert.True(lowEndDb < 0, $"{preset.Name} should tame low-end rumble");
            Assert.True(presenceDb > 0, $"{preset.Name} should lift presence/footsteps");
        }
    }

    [Fact]
    public void Tilt_clamps_and_emits_only_non_zero_bands()
    {
        Assert.True(EqTilt.Neutral.IsNeutral);
        Assert.Empty(EqTilt.Neutral.ToBands());
        Assert.Equal(new EqTilt(-6, 6, 0), new EqTilt(-10, 12, double.NaN).Clamp());
        Assert.Equal(2, new EqTilt(-2, 0, 3).ToBands().Length);
    }

    [Fact]
    public void Band_clamp_repairs_invalid_numbers()
    {
        var clamped = new EqBand(EqFilterType.Peaking, double.NaN, 50, double.PositiveInfinity).Clamp();
        Assert.Equal(1000.0, clamped.FrequencyHz);
        Assert.Equal(EqBand.MaxGainDb, clamped.GainDb);
        Assert.Equal(1.0, clamped.Q);
    }
}
