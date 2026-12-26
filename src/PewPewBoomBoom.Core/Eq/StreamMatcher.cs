namespace PewPewBoomBoom.Core.Eq;

/// <summary>What the equalizer sees of one stream.</summary>
/// <param name="Turn">Changes whenever the place goes to another stream.</param>
/// <param name="Blocks">How many blocks of sound it has played.</param>
/// <param name="Peaks">The highest level of each of the last blocks.</param>
public readonly record struct StreamState(bool IsOpen, uint Turn, uint Blocks, float[] Peaks);

/// <summary>
/// Finds out which app each stream belongs to, because Windows doesn't tell an equalizer whose sound it gets. The level
/// that Windows shows for an app is the highest one among its stream's last blocks, exact to the last bit. So a level
/// that turns up in the history of one stream gives the app away.
/// </summary>
public sealed class StreamMatcher
{
    /// <summary>A stream without a new block for this long, in ms, is silent.</summary>
    private const long Pause = 500;

    /// <summary>What a level counts that hasn't been seen before, or that stays the same as with a steady tone.</summary>
    private const int NewLevel = 50;
    private const int SameLevel = 1;
    private const int Proof = 100;

    private Place[] _places = [];

    /// <summary>Takes in the state of the streams.</summary>
    /// <returns>Whether any of them plays without a known app.</returns>
    public bool Look(IReadOnlyList<StreamState> streams, long now)
    {
        if (_places.Length != streams.Count)
        {
            _places = [.. streams.Select(_ => new Place())];
        }

        var isSearching = false;
        for (var i = 0; i < _places.Length; i++)
        {
            var place = _places[i];
            var stream = streams[i];
            if (stream.Turn != place.Turn)
            {
                _places[i] = place = new Place { Turn = stream.Turn };
            }

            if (stream.IsOpen && stream.Blocks != place.Blocks)
            {
                place.LastBlock = now;
            }

            place.Blocks = stream.Blocks;
            place.IsPlaying = stream.IsOpen && place.LastBlock is { } last && now - last < Pause;
            isSearching |= place is { IsPlaying: true, Process: null };
        }

        return isSearching;
    }

    /// <summary>Compares the levels of the apps with the streams from the last <see cref="Look"/>.</summary>
    public void Compare(IReadOnlyList<StreamState> streams, IEnumerable<(int ProcessId, float Level)> levels)
    {
        foreach (var (process, level) in levels.Where(l => l.Level > 0))
        {
            // A level found in more than one stream proves nothing.
            var found = Enumerable.Range(0, _places.Length).Where(i => _places[i].IsPlaying && streams[i].Peaks.Contains(level)).Take(2).ToList();
            if (found is [var only])
            {
                _places[only].Hit(process, level);
            }
        }
    }

    /// <summary>The process behind each stream, or null while it isn't known.</summary>
    public IReadOnlyList<int?> Processes => [.. _places.Select(p => p.Process)];

    /// <summary>The channel for a stream whose app isn't known yet: the only one with an app that has no stream, if there is just one.</summary>
    public ChannelId? Fallback(IEnumerable<EqApp> apps)
    {
        var known = _places.Where(p => p.IsPlaying).Select(p => p.Process).OfType<int>().ToHashSet();
        return apps.Where(a => !known.Contains(a.ProcessId)).Select(a => a.Channel).Distinct().Take(2).ToList() is [var only] ? only : null;
    }

    private sealed class Place
    {
        private readonly Dictionary<int, (int Score, float Level)> _hits = [];

        public uint Turn { get; init; }

        public uint Blocks { get; set; }

        public long? LastBlock { get; set; }

        public bool IsPlaying { get; set; }

        public int? Process { get; private set; }

        public void Hit(int process, float level)
        {
            if (Process is not null)
            {
                return;
            }

            var (score, last) = _hits.GetValueOrDefault(process);
            score += last.Equals(level) ? SameLevel : NewLevel;
            _hits[process] = (score, level);
            if (score >= Proof && _hits.All(h => h.Key == process || score > h.Value.Score * 3))
            {
                Process = process;
            }
        }
    }
}
