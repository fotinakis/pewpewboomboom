namespace PewPewBoomBoom.Core;

/// <summary>
/// Tracks optimistic expectations, a temporary preview, and pending fader volume on top of the latest mixer view.
/// </summary>
public sealed class ChannelProjection
{
    private const double VolumeTolerance = 0.0001;

    private readonly List<Expected> _expected = [];
    private Func<ChannelView, ChannelView>? _preview;
    private double? _pendingVolume;

    public ChannelView? Effective { get; private set; }

    public ChannelView? Current => Effective is null ? null : _preview?.Invoke(Effective) ?? Effective;

    public void SetPendingVolume(double volume) => _pendingVolume = volume;

    public (ChannelView? View, double? AcceptedVolume) Update(ChannelView serverView)
    {
        // Views made before a change are still on their way. Following them would make a dropped item jump back.
        _expected.RemoveAll(e => e.IsApplied);
        Effective = _expected.Aggregate(serverView, (v, e) => e.Change(v));

        double? acceptedVolume = null;
        if (_pendingVolume is null || Math.Abs(_pendingVolume.Value - serverView.Volume) < VolumeTolerance)
        {
            _pendingVolume = null;
            acceptedVolume = serverView.Volume;
        }

        return (Current, acceptedVolume);
    }

    /// <summary>Shows a change that has been sent to the mixer, until the mixer applies it.</summary>
    /// <returns>Call this when the mixer makes the change. Any thread will do.</returns>
    public Action Expect(Func<ChannelView, ChannelView> change)
    {
        var expected = new Expected(change);
        _expected.Add(expected);
        Effective = Effective is null ? null : change(Effective);
        return expected.Apply;
    }

    public void Preview(Func<ChannelView, ChannelView>? change) => _preview = change;

    private sealed class Expected(Func<ChannelView, ChannelView> change)
    {
        private volatile bool _isApplied;

        public Func<ChannelView, ChannelView> Change { get; } = change;

        public bool IsApplied => _isApplied;

        public void Apply() => _isApplied = true;
    }
}
