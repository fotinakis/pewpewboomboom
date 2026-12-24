using PewPewBoomBoom.Core;

namespace PewPewBoomBoom.SteelSeries;

/// <summary>
/// Decides how long to wait before asking the headset again: briefly while the dial is moving, so sound keeps up
/// with the hand, and longer the rest of the time, so the headset is mostly left alone.
/// </summary>
public sealed class DialPace(TimeSpan? resting = null, TimeSpan? moving = null, TimeProvider? time = null)
{
    private static readonly TimeSpan SettleTime = TimeSpan.FromSeconds(1);

    private readonly TimeSpan _resting = resting ?? TimeSpan.FromMilliseconds(100);
    private readonly TimeSpan _moving = moving ?? TimeSpan.FromMilliseconds(15);
    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private BalanceDial? _last;
    private DateTimeOffset _movingUntil;

    public TimeSpan Next(BalanceDial dial)
    {
        var now = _time.GetUtcNow();
        if (_last is not null && _last != dial)
        {
            _movingUntil = now + SettleTime;
        }

        _last = dial;
        return now < _movingUntil ? _moving : _resting;
    }

    /// <summary>The wait after a lost reply.</summary>
    public TimeSpan Resting => _resting;
}
