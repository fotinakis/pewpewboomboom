namespace PewPewBoomBoom.Core;

/// <summary>Finds pinned apps that keep playing on the wrong device. They ignored the move and need a restart.</summary>
public sealed class StuckAppDetector(TimeProvider time)
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(5);
    private readonly Dictionary<string, long> _misplacedSince = [];

    public IReadOnlySet<string> Update(
        ILookup<string, AudioSession> apps, MixerSettings settings, IReadOnlyDictionary<ChannelId, string?> targets)
    {
        var misplaced = apps.Where(app => IsMisplaced(app, settings.ChannelFor(app.Key), targets)).Select(app => app.Key).ToHashSet();
        foreach (var key in _misplacedSince.Keys.Where(key => !misplaced.Contains(key)).ToList())
        {
            _misplacedSince.Remove(key);
        }

        var now = time.GetTimestamp();
        foreach (var key in misplaced)
        {
            _misplacedSince.TryAdd(key, now);
        }

        return _misplacedSince.Where(p => time.GetElapsedTime(p.Value, now) >= Patience).Select(p => p.Key).ToHashSet();
    }

    private static bool IsMisplaced(IEnumerable<AudioSession> sessions, ChannelId channel, IReadOnlyDictionary<ChannelId, string?> targets)
    {
        var playing = sessions.Where(s => s.IsPlaying).ToList();
        return channel != ChannelId.Master && targets[channel] is { } target && playing.Count > 0 && !playing.Exists(s => s.DeviceId == target);
    }
}
