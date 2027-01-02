using System.IO.MemoryMappedFiles;
using PewPewBoomBoom.Core;

namespace PewPewBoomBoom.Windows;

public sealed record EqStreamTelemetry(
    int SlotIndex,
    uint StreamId,
    ulong LastProcessMs,
    ulong EndpointHash,
    uint SampleRate,
    uint ChannelCount,
    ChannelId? AssignedChannel,
    float PrePeak,
    float PostPeak,
    uint LastBucketTick,
    float[] PeakHistory);

/// <summary>
/// Lock-free shared-memory IPC channel matching `src/PewPewBoomBoom.Apo/src/shm.rs`.
/// </summary>
public sealed unsafe class EqSharedMemory : IDisposable
{
    public const uint Magic = 0x50424551; // "PBEQ"
    public const uint Version = 1;
    public const int ChannelCount = 4; // 0=Master, 1=Game, 2=Chat, 3=Aux
    public const uint UnassignedChannel = uint.MaxValue;
    public const int MaxBands = 12;
    public const int MaxStreams = 64;
    public const int PeakBuckets = 16;

    public const int HeaderSize = 64;
    public const int ChannelSlotSize = 256;
    public const int StreamSlotSize = 128;
    public const int BandWireSize = 20;
    public const int ChannelsOffset = HeaderSize;
    public const int StreamsOffset = ChannelsOffset + (ChannelCount * ChannelSlotSize);
    public const int TotalSize = StreamsOffset + (MaxStreams * StreamSlotSize);

    // Header field offsets.
    private const int MagicOffset = 0;
    private const int VersionOffset = 4;
    private const int HeartbeatOffset = 8;
    private const int GlobalEnabledOffset = 16;

    // Channel slot field offsets.
    private const int ChannelSeqOffset = 0;
    private const int ChannelActiveOffset = 4;
    private const int ChannelBandCountOffset = 8;
    private const int ChannelPreampOffset = 12;
    private const int ChannelBandsOffset = 16;

    // Stream slot field offsets.
    private const int StreamInUseOffset = 0;
    private const int StreamIdOffset = 4;
    private const int StreamLastProcessMsOffset = 8;
    private const int StreamEndpointHashOffset = 16;
    private const int StreamSampleRateOffset = 24;
    private const int StreamChannelCountOffset = 28;
    private const int StreamAssignedChannelOffset = 32;
    private const int StreamPrePeakOffset = 36;
    private const int StreamPostPeakOffset = 40;
    private const int StreamLastBucketTickOffset = 44;
    private const int StreamPeakHistoryOffset = 48;

    private readonly FileStream _file;
    private readonly MemoryMappedFile _mmf;
    private readonly MemoryMappedViewAccessor _view;
    private byte* _basePtr;
    private bool _disposed;

    private EqSharedMemory(FileStream file, MemoryMappedFile mmf, MemoryMappedViewAccessor view, byte* basePtr)
    {
        _file = file;
        _mmf = mmf;
        _view = view;
        _basePtr = basePtr;
    }

    public static EqSharedMemory CreateOrOpen(string path, bool createIfMissing)
    {
        var directory = Path.GetDirectoryName(path);
        if (createIfMissing && !string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var mode = createIfMissing ? FileMode.OpenOrCreate : FileMode.Open;
        var file = new FileStream(path, mode, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete);
        MemoryMappedFile? mmf = null;
        MemoryMappedViewAccessor? view = null;
        byte* ptr = null;
        var acquired = false;
        try
        {
            if (file.Length < TotalSize)
            {
                if (!createIfMissing)
                {
                    throw new InvalidDataException($"EQ shared memory file is too small ({file.Length} bytes).");
                }

                file.SetLength(TotalSize);
            }

            mmf = MemoryMappedFile.CreateFromFile(file, null, TotalSize, MemoryMappedFileAccess.ReadWrite, HandleInheritability.None, leaveOpen: true);
            view = mmf.CreateViewAccessor(0, TotalSize, MemoryMappedFileAccess.ReadWrite);
            view.SafeMemoryMappedViewHandle.AcquirePointer(ref ptr);
            acquired = true;

            var shm = new EqSharedMemory(file, mmf, view, ptr);
            var magic = Volatile.Read(ref *(uint*)(ptr + MagicOffset));
            var version = Volatile.Read(ref *(uint*)(ptr + VersionOffset));
            if (magic != Magic || version != Version)
            {
                if (!createIfMissing)
                {
                    throw new InvalidDataException($"Unexpected EQ shared memory header (magic=0x{magic:X8}, version={version}).");
                }

                new Span<byte>(ptr, TotalSize).Clear();
                Volatile.Write(ref *(uint*)(ptr + MagicOffset), Magic);
                Volatile.Write(ref *(uint*)(ptr + VersionOffset), Version);
                for (var i = 0; i < MaxStreams; i++)
                {
                    var slot = ptr + StreamsOffset + (i * StreamSlotSize);
                    Volatile.Write(ref *(uint*)(slot + StreamAssignedChannelOffset), UnassignedChannel);
                }
            }

            return shm;
        }
        catch
        {
            if (acquired && view is not null)
            {
                view.SafeMemoryMappedViewHandle.ReleasePointer();
            }

            view?.Dispose();
            mmf?.Dispose();
            file.Dispose();
            throw;
        }
    }

    public static int? ChannelIndex(ChannelId id) => id switch
    {
        ChannelId.Master => 0,
        ChannelId.Game => 1,
        ChannelId.Chat => 2,
        ChannelId.Aux => 3,
        _ => null,
    };

    public static ChannelId? ChannelFromIndex(uint index) => index switch
    {
        0 => ChannelId.Master,
        1 => ChannelId.Game,
        2 => ChannelId.Chat,
        3 => ChannelId.Aux,
        _ => null,
    };

    public void WriteHeartbeat(ulong tickMs)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        Volatile.Write(ref *(ulong*)(_basePtr + HeartbeatOffset), tickMs);
    }

    public void SetGlobalEnabled(bool enabled)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        Volatile.Write(ref *(uint*)(_basePtr + GlobalEnabledOffset), enabled ? 1u : 0u);
    }

    public void WriteChannel(ChannelId channel, ResolvedChannelEq eq)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (ChannelIndex(channel) is not { } idx)
        {
            return;
        }

        var slot = _basePtr + ChannelsOffset + (idx * ChannelSlotSize);
        var seqPtr = (uint*)(slot + ChannelSeqOffset);
        var currentSeq = Volatile.Read(ref *seqPtr);
        var oddSeq = (currentSeq | 1u);
        Volatile.Write(ref *seqPtr, oddSeq);
        Thread.MemoryBarrier();

        var count = eq.IsActive ? Math.Min(eq.EffectiveBands.Length, MaxBands) : 0;
        Volatile.Write(ref *(uint*)(slot + ChannelActiveOffset), eq.IsActive && count > 0 ? 1u : 0u);
        Volatile.Write(ref *(uint*)(slot + ChannelBandCountOffset), (uint)count);
        Volatile.Write(ref *(float*)(slot + ChannelPreampOffset), (float)eq.PreampDb);

        for (var i = 0; i < count; i++)
        {
            var band = eq.EffectiveBands[i].Clamp();
            var bandPtr = slot + ChannelBandsOffset + (i * BandWireSize);
            Volatile.Write(ref *(uint*)(bandPtr + 0), (uint)band.Type);
            Volatile.Write(ref *(uint*)(bandPtr + 4), band.Enabled ? 1u : 0u);
            Volatile.Write(ref *(float*)(bandPtr + 8), (float)band.FrequencyHz);
            Volatile.Write(ref *(float*)(bandPtr + 12), (float)band.GainDb);
            Volatile.Write(ref *(float*)(bandPtr + 16), (float)band.Q);
        }

        Thread.MemoryBarrier();
        Volatile.Write(ref *seqPtr, oddSeq + 1u);
    }

    public bool TryReadChannel(ChannelId channel, out uint seq, out bool active, out float preampDb, out EqBand[] bands)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        seq = 0;
        active = false;
        preampDb = 0f;
        bands = [];
        if (ChannelIndex(channel) is not { } idx)
        {
            return false;
        }

        var slot = _basePtr + ChannelsOffset + (idx * ChannelSlotSize);
        var seqPtr = (uint*)(slot + ChannelSeqOffset);
        for (var attempt = 0; attempt < 4; attempt++)
        {
            var seq1 = Volatile.Read(ref *seqPtr);
            if ((seq1 & 1u) != 0)
            {
                continue;
            }

            var isActive = Volatile.Read(ref *(uint*)(slot + ChannelActiveOffset)) != 0;
            var count = Math.Min((int)Volatile.Read(ref *(uint*)(slot + ChannelBandCountOffset)), MaxBands);
            var preamp = Volatile.Read(ref *(float*)(slot + ChannelPreampOffset));
            var list = new EqBand[count];
            for (var i = 0; i < count; i++)
            {
                var bandPtr = slot + ChannelBandsOffset + (i * BandWireSize);
                var type = (EqFilterType)Volatile.Read(ref *(uint*)(bandPtr + 0));
                var enabled = Volatile.Read(ref *(uint*)(bandPtr + 4)) != 0;
                var freq = Volatile.Read(ref *(float*)(bandPtr + 8));
                var gain = Volatile.Read(ref *(float*)(bandPtr + 12));
                var q = Volatile.Read(ref *(float*)(bandPtr + 16));
                list[i] = new EqBand(type, freq, gain, q, enabled);
            }

            Thread.MemoryBarrier();
            var seq2 = Volatile.Read(ref *seqPtr);
            if (seq1 == seq2)
            {
                seq = seq1;
                active = isActive;
                preampDb = preamp;
                bands = list;
                return true;
            }
        }

        return false;
    }

    public List<EqStreamTelemetry> ReadStreams()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        List<EqStreamTelemetry> result = [];
        for (var i = 0; i < MaxStreams; i++)
        {
            var slot = _basePtr + StreamsOffset + (i * StreamSlotSize);
            if (Volatile.Read(ref *(uint*)(slot + StreamInUseOffset)) == 0)
            {
                continue;
            }

            var history = new float[PeakBuckets];
            for (var b = 0; b < PeakBuckets; b++)
            {
                history[b] = BitConverter.UInt32BitsToSingle(Volatile.Read(ref *(uint*)(slot + StreamPeakHistoryOffset + (b * 4))));
            }

            result.Add(new EqStreamTelemetry(
                SlotIndex: i,
                StreamId: Volatile.Read(ref *(uint*)(slot + StreamIdOffset)),
                LastProcessMs: Volatile.Read(ref *(ulong*)(slot + StreamLastProcessMsOffset)),
                EndpointHash: Volatile.Read(ref *(ulong*)(slot + StreamEndpointHashOffset)),
                SampleRate: Volatile.Read(ref *(uint*)(slot + StreamSampleRateOffset)),
                ChannelCount: Volatile.Read(ref *(uint*)(slot + StreamChannelCountOffset)),
                AssignedChannel: ChannelFromIndex(Volatile.Read(ref *(uint*)(slot + StreamAssignedChannelOffset))),
                PrePeak: BitConverter.UInt32BitsToSingle(Volatile.Read(ref *(uint*)(slot + StreamPrePeakOffset))),
                PostPeak: BitConverter.UInt32BitsToSingle(Volatile.Read(ref *(uint*)(slot + StreamPostPeakOffset))),
                LastBucketTick: Volatile.Read(ref *(uint*)(slot + StreamLastBucketTickOffset)),
                PeakHistory: history));
        }

        return result;
    }

    public void AssignStreamChannel(int slotIndex, ChannelId? channel)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentOutOfRangeException.ThrowIfNegative(slotIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(slotIndex, MaxStreams);

        var slot = _basePtr + StreamsOffset + (slotIndex * StreamSlotSize);
        var value = channel is { } id && ChannelIndex(id) is { } idx ? (uint)idx : UnassignedChannel;
        Volatile.Write(ref *(uint*)(slot + StreamAssignedChannelOffset), value);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _view.SafeMemoryMappedViewHandle.ReleasePointer();
        _basePtr = null;
        _view.Dispose();
        _mmf.Dispose();
        _file.Dispose();
    }
}
