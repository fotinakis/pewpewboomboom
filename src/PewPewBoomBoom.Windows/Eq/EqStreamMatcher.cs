using PewPewBoomBoom.Core;

namespace PewPewBoomBoom.Windows;

public sealed record SessionMeterSample(
    string EndpointId,
    ulong EndpointHash,
    string AppKey,
    ChannelId Channel,
    float Peak,
    bool IsPlaying);

/// <summary>
/// Matches anonymous APO streams back to render channels by correlating rolling post-EQ peaks against
/// Core Audio session peaks grouped by app (supporting multi-process apps such as Discord).
/// </summary>
public sealed class EqStreamMatcher
{
    public const int PeakBuckets = EqSharedMemory.PeakBuckets;
    public const ulong BucketMs = 50;
    private const ulong StreamStaleMs = 5000;
    private const float NonSilentThreshold = 0.001f;
    private const float LoudThreshold = 0.01f;
    private const float MismatchLoud = 0.005f;
    private const float MismatchSilent = 0.0005f;
    private const int MinNonSilentBuckets = 4;
    private const double MinMatchScore = 0.75;
    private const double MinLeadMargin = 0.10;

    private readonly Dictionary<(ulong EndpointHash, string AppKey), AppHistory> _histories = [];
    private readonly Dictionary<uint, LockedMatch> _locks = [];

    public Dictionary<int, ChannelId?> Match(
        IReadOnlyList<EqStreamTelemetry> streams,
        IReadOnlyList<SessionMeterSample> sessions,
        IReadOnlyDictionary<string, ChannelId> appChannels,
        ulong nowMs)
    {
        var tick = (uint)(nowMs / BucketMs);
        RecordSessions(sessions, tick);

        var activeStreamIds = new HashSet<uint>();
        var result = new Dictionary<int, ChannelId?>();

        foreach (var stream in streams)
        {
            if (nowMs > stream.LastProcessMs && nowMs - stream.LastProcessMs > StreamStaleMs)
            {
                continue;
            }

            activeStreamIds.Add(stream.StreamId);

            var candidates = GetCandidates(stream.EndpointHash, sessions, appChannels);
            if (candidates.Count == 0)
            {
                result[stream.SlotIndex] = null;
                continue;
            }

            // Fast path: when every active session on the endpoint belongs to one render channel, assign immediately.
            var singleChannel = candidates[0].Channel;
            if (candidates.All(c => c.Channel == singleChannel))
            {
                result[stream.SlotIndex] = singleChannel;
                continue;
            }

            // Locked match path: reuse a previously verified app match unless contradicted by silence mismatch.
            if (_locks.TryGetValue(stream.StreamId, out var existing)
                && appChannels.TryGetValue(existing.AppKey, out var lockedChannel)
                && lockedChannel.SupportsEq()
                && !HasSilenceContradiction(stream, existing.AppKey, tick))
            {
                _locks[stream.StreamId] = existing with { LastConfirmedMs = nowMs };
                result[stream.SlotIndex] = lockedChannel;
                continue;
            }

            // Correlation path: match rolling 16-bucket peak histories.
            var best = FindBestCorrelation(stream, candidates);
            if (best is { } match)
            {
                _locks[stream.StreamId] = new LockedMatch(match.AppKey, match.Score, nowMs);
                result[stream.SlotIndex] = match.Channel;
            }
            else
            {
                _locks.Remove(stream.StreamId);
                result[stream.SlotIndex] = null;
            }
        }

        foreach (var staleId in _locks.Keys.Where(id => !activeStreamIds.Contains(id)).ToList())
        {
            _locks.Remove(staleId);
        }

        return result;
    }

    private void RecordSessions(IReadOnlyList<SessionMeterSample> sessions, uint tick)
    {
        var seen = new HashSet<(ulong EndpointHash, string AppKey)>();
        foreach (var s in sessions)
        {
            if (string.IsNullOrEmpty(s.AppKey) || !s.Channel.SupportsEq())
            {
                continue;
            }

            var key = (s.EndpointHash, s.AppKey.ToLowerInvariant());
            seen.Add(key);
            if (!_histories.TryGetValue(key, out var history))
            {
                _histories[key] = history = new AppHistory(tick);
            }

            history.Record(tick, s.Peak);
        }

        // Advance unseen histories with silence so stale peaks age out cleanly.
        foreach (var (key, history) in _histories)
        {
            if (!seen.Contains(key))
            {
                history.Record(tick, 0f);
            }
        }
    }

    private static List<Candidate> GetCandidates(
        ulong endpointHash,
        IReadOnlyList<SessionMeterSample> sessions,
        IReadOnlyDictionary<string, ChannelId> appChannels)
    {
        var byApp = new Dictionary<string, (ulong EndpointHash, ChannelId Channel)>(StringComparer.OrdinalIgnoreCase);
        foreach (var s in sessions)
        {
            if (!s.IsPlaying && s.Peak < NonSilentThreshold)
            {
                continue;
            }

            if (endpointHash != 0 && s.EndpointHash != endpointHash)
            {
                continue;
            }

            if (!appChannels.TryGetValue(s.AppKey, out var channel) || !channel.SupportsEq())
            {
                continue;
            }

            byApp.TryAdd(s.AppKey, (s.EndpointHash, channel));
        }

        return [.. byApp.Select(kv => new Candidate(kv.Value.EndpointHash, kv.Key, kv.Value.Channel))];
    }

    private bool HasSilenceContradiction(EqStreamTelemetry stream, string appKey, uint curTick)
    {
        var lowered = appKey.ToLowerInvariant();
        if (stream.EndpointHash != 0 && _histories.TryGetValue((stream.EndpointHash, lowered), out var exact))
        {
            return IsStreamLoudWhileAppSilent(stream, exact, curTick);
        }

        var matching = _histories.Where(kv => kv.Key.AppKey == lowered).Select(kv => kv.Value).ToList();
        return matching.Count > 0 && matching.All(h => IsStreamLoudWhileAppSilent(stream, h, curTick));
    }

    private static bool IsStreamLoudWhileAppSilent(EqStreamTelemetry stream, AppHistory app, uint curTick)
    {
        var streamMax = 0f;
        var appMax = 0f;
        for (uint back = 0; back < 6; back++)
        {
            var t = curTick - back;
            if (curTick - stream.LastBucketTick <= back)
            {
                streamMax = Math.Max(streamMax, stream.PeakHistory[t % PeakBuckets]);
            }

            if (curTick - app.LastTick <= back)
            {
                appMax = Math.Max(appMax, app.Buckets[t % PeakBuckets]);
            }
        }

        return streamMax > LoudThreshold && appMax < MismatchSilent;
    }

    private (string AppKey, ChannelId Channel, double Score)? FindBestCorrelation(
        EqStreamTelemetry stream,
        List<Candidate> candidates)
    {
        string? bestKey = null;
        var bestChannel = ChannelId.Master;
        var bestScore = double.NegativeInfinity;
        var runnerUpScore = double.NegativeInfinity;

        foreach (var candidate in candidates)
        {
            var key = (candidate.EndpointHash, candidate.AppKey.ToLowerInvariant());
            if (!_histories.TryGetValue(key, out var history))
            {
                continue;
            }

            var score = ScorePair(stream, history);
            if (score > bestScore)
            {
                runnerUpScore = bestScore;
                bestScore = score;
                bestKey = candidate.AppKey;
                bestChannel = candidate.Channel;
            }
            else if (score > runnerUpScore)
            {
                runnerUpScore = score;
            }
        }

        if (bestKey is null || bestScore < MinMatchScore || (runnerUpScore > 0 && bestScore - runnerUpScore < MinLeadMargin))
        {
            return null;
        }

        return (bestKey, bestChannel, bestScore);
    }

    private static double ScorePair(EqStreamTelemetry stream, AppHistory app)
    {
        var minTick = stream.LastBucketTick;
        if (unchecked((int)(app.LastTick - minTick)) < 0)
        {
            minTick = app.LastTick;
        }

        double dot = 0, normS = 0, normA = 0;
        var nonSilent = 0;
        var mismatches = 0;
        var compared = 0;

        for (uint back = 0; back < PeakBuckets; back++)
        {
            var t = minTick - back;
            if (stream.LastBucketTick - t >= PeakBuckets || app.LastTick - t >= PeakBuckets)
            {
                continue;
            }

            var s = stream.PeakHistory[t % PeakBuckets];
            var a = app.Buckets[t % PeakBuckets];
            compared++;

            if (s > NonSilentThreshold || a > NonSilentThreshold)
            {
                nonSilent++;
            }

            if ((s > MismatchLoud && a < MismatchSilent) || (a > MismatchLoud && s < MismatchSilent))
            {
                mismatches++;
            }

            dot += (double)s * a;
            normS += (double)s * s;
            normA += (double)a * a;
        }

        if (compared < MinNonSilentBuckets || nonSilent < MinNonSilentBuckets || normS <= 1e-12 || normA <= 1e-12)
        {
            return double.NegativeInfinity;
        }

        var cosine = dot / Math.Sqrt(normS * normA);
        var mismatchPenalty = (double)mismatches / nonSilent * 0.5;
        return cosine - mismatchPenalty;
    }

    private sealed record Candidate(ulong EndpointHash, string AppKey, ChannelId Channel);

    private sealed record LockedMatch(string AppKey, double Confidence, ulong LastConfirmedMs);

    private sealed class AppHistory(uint initialTick)
    {
        public float[] Buckets { get; } = new float[PeakBuckets];

        public uint LastTick { get; private set; } = initialTick;

        public void Record(uint tick, float peak)
        {
            if (tick == LastTick)
            {
                var idx = tick % PeakBuckets;
                if (peak > Buckets[idx])
                {
                    Buckets[idx] = peak;
                }

                return;
            }

            var delta = tick - LastTick;
            if (delta >= PeakBuckets)
            {
                Array.Clear(Buckets);
            }
            else if (delta < 1000)
            {
                for (uint step = 1; step <= delta; step++)
                {
                    Buckets[(LastTick + step) % PeakBuckets] = 0f;
                }
            }
            else
            {
                Array.Clear(Buckets);
            }

            Buckets[tick % PeakBuckets] = peak;
            LastTick = tick;
        }
    }
}
