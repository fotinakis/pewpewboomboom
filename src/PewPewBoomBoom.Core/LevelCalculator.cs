namespace PewPewBoomBoom.Core;

public readonly record struct Level(float Volume, bool Muted)
{
    private const float Tolerance = 0.005f;

    public bool Matches(float volume, bool muted) => Muted == muted && Math.Abs(Volume - volume) <= Tolerance;
}

/// <summary>The one volume formula: master × channel × dial.</summary>
public static class LevelCalculator
{
    public static Level ForApps(MixerSettings settings, ChannelId channel, bool hasDevice, BalanceDial? dial)
    {
        var master = settings[ChannelId.Master];
        var own = settings[channel];
        var volume = channel == ChannelId.Master ? master.Volume : master.Volume * own.Volume;
        volume *= channel switch
        {
            ChannelId.Game => dial?.Game ?? 1,
            ChannelId.Chat => dial?.Chat ?? 1,
            _ => 1,
        };
        return new Level((float)volume, !hasDevice || master.Muted || own.Muted);
    }

    /// <summary>Master doesn't affect the mic.</summary>
    public static Level ForMic(MixerSettings settings, bool hasDevice) =>
        new((float)settings[ChannelId.Mic].Volume, !hasDevice || settings[ChannelId.Mic].Muted);
}
