namespace PewPewBoomBoom.Core;

/// <summary>Records compare lists by reference, so views need their own comparison.</summary>
public static class MixerViewComparer
{
    public static bool Same(MixerView? a, MixerView? b)
    {
        if (a is null || b is null)
        {
            return ReferenceEquals(a, b);
        }

        return a.Balance == b.Balance
            && a.Batteries.SequenceEqual(b.Batteries)
            && a.ShowAux == b.ShowAux
            && a.RoutingAvailable == b.RoutingAvailable
            && a.Channels.Count == b.Channels.Count
            && a.Channels.Zip(b.Channels).All(p => Same(p.First, p.Second));
    }

    private static bool Same(ChannelView a, ChannelView b) =>
        a.Id == b.Id
        && a.Volume.Equals(b.Volume)
        && a.IsMuted == b.IsMuted
        && a.Devices.SequenceEqual(b.Devices)
        && a.Apps.SequenceEqual(b.Apps)
        && a.Eq == b.Eq;
}
