using PewPewBoomBoom.Core;
using PewPewBoomBoom.Windows;

namespace PewPewBoomBoom.Windows.Tests;

public sealed class EqSharedMemoryTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"ppbb-shm-{Guid.NewGuid():N}.bin");

    [Fact]
    public void Layout_constants_match_rust_abi_and_hash_is_case_insensitive()
    {
        Assert.Equal(64, EqSharedMemory.HeaderSize);
        Assert.Equal(256, EqSharedMemory.ChannelSlotSize);
        Assert.Equal(128, EqSharedMemory.StreamSlotSize);
        Assert.Equal(20, EqSharedMemory.BandWireSize);
        Assert.Equal(64, EqSharedMemory.ChannelsOffset);
        Assert.Equal(1088, EqSharedMemory.StreamsOffset);
        Assert.Equal(9280, EqSharedMemory.TotalSize);

        Assert.Equal(
            EqApoConstants.Fnv1a64Lowercase("{b89177cf-ffee-47ba-a79b-303d915b7d8a}"),
            EqApoConstants.Fnv1a64Lowercase("{B89177CF-FFEE-47BA-A79B-303D915B7D8A}"));
        Assert.Equal(0xcbf29ce484222325UL, EqApoConstants.Fnv1a64Lowercase(""));
    }

    [Fact]
    public void Round_trips_channel_config_via_seqlock_and_rejects_mic()
    {
        using var shm = EqSharedMemory.CreateOrOpen(_path, createIfMissing: true);
        var resolved = EqResolver.Resolve(
            ChannelId.Game,
            new ChannelEqSettings { Enabled = true, PresetId = EqPresets.OverwatchId, Tilt = new EqTilt(-1.0, 1.5, 0.0) },
            []);

        shm.WriteChannel(ChannelId.Game, resolved);
        Assert.True(shm.TryReadChannel(ChannelId.Game, out var seq, out var active, out var preampDb, out var bands));
        Assert.Equal(2u, seq);
        Assert.True(active);
        Assert.Equal((float)resolved.PreampDb, preampDb, 1e-5f);
        Assert.Equal(resolved.EffectiveBands.Length, bands.Length);
        Assert.Equal(resolved.EffectiveBands[0].Type, bands[0].Type);
        Assert.Equal((float)resolved.EffectiveBands[0].FrequencyHz, (float)bands[0].FrequencyHz);
        Assert.Equal((float)resolved.EffectiveBands[0].GainDb, (float)bands[0].GainDb);

        Assert.False(shm.TryReadChannel(ChannelId.Mic, out _, out _, out _, out _));
        Assert.Null(EqSharedMemory.ChannelIndex(ChannelId.Mic));
    }

    public void Dispose()
    {
        if (File.Exists(_path))
        {
            File.Delete(_path);
        }
    }
}
