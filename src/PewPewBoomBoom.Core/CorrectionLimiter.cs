namespace PewPewBoomBoom.Core;

/// <summary>
/// Stops an endless tug-of-war when another program keeps undoing the same setting.
/// After a burst of corrections it waits before trying again.
/// </summary>
public sealed class CorrectionLimiter(TimeProvider time, int burst = 5, int windowSeconds = 10)
{
    private readonly Dictionary<string, Queue<DateTimeOffset>> _history = [];

    public bool TryCorrect(string key)
    {
        var now = time.GetUtcNow();
        if (!_history.TryGetValue(key, out var times))
        {
            _history[key] = times = new Queue<DateTimeOffset>();
        }

        while (times.TryPeek(out var oldest) && now - oldest > TimeSpan.FromSeconds(windowSeconds))
        {
            times.Dequeue();
        }

        if (times.Count >= burst)
        {
            return false;
        }

        times.Enqueue(now);
        return true;
    }

    /// <summary>Forget the past after the user makes a choice, so their change always applies at once.</summary>
    public void Reset() => _history.Clear();
}
