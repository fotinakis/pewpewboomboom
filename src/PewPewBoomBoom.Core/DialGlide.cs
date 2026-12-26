namespace PewPewBoomBoom.Core;

/// <summary>
/// Moves the balance smoothly between the dial's readings, so volumes don't jump. A glide lasts about as long as the
/// time between readings of a turning dial, which makes a steady turn sound steady.
/// </summary>
public sealed class DialGlide(TimeProvider time)
{
    private static readonly TimeSpan Duration = TimeSpan.FromMilliseconds(100);

    private BalanceDial? _from;
    private BalanceDial? _target;
    private long _start;

    /// <summary>True when the last <see cref="Follow"/> hadn't reached the reading yet, so it should be called again soon.</summary>
    public bool IsMoving { get; private set; }

    /// <returns>The balance to use now. A dial that appears or disappears takes effect at once.</returns>
    public BalanceDial? Follow(BalanceDial? reading)
    {
        if (reading is null || _target is null)
        {
            _from = reading;
            _target = reading;
        }
        else if (reading != _target)
        {
            _from = Current();
            _target = reading;
            _start = time.GetTimestamp();
        }

        var current = Current();
        IsMoving = current != _target;
        return current;
    }

    private BalanceDial? Current()
    {
        var progress = time.GetElapsedTime(_start) / Duration;
        return _from is null || _target is null || _from == _target || progress >= 1
            ? _target
            : new BalanceDial(Between(_from.Game, _target.Game, progress), Between(_from.Chat, _target.Chat, progress));
    }

    private static double Between(double from, double to, double progress) => from + ((to - from) * progress);
}
