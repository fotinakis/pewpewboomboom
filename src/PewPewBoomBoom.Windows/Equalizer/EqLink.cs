using System.IO.MemoryMappedFiles;
using PewPewBoomBoom.Core.Eq;

namespace PewPewBoomBoom.Windows.Equalizer;

/// <summary>
/// The memory that the app and the plug-in share. The plug-in's link.rs describes it, and has the same numbers in its
/// tests. Reading and writing never waits for the other side.
/// </summary>
public sealed unsafe class EqLink : IDisposable
{
    public const int Size = Streams + (StreamCount * StreamSize);

    /// <summary>Stands for a stream whose app isn't known, and for no curve.</summary>
    public const uint None = uint.MaxValue;

    public const int StreamCount = 64;
    public const int CurveCount = 4;

    internal const int Alive = 0;
    internal const int FallbackCurve = 8;
    internal const int Curves = 16;
    internal const int Streams = 176;
    internal const int StreamSize = 144;
    internal const int Owner = 0;
    internal const int Turn = 4;
    internal const int Curve = 8;
    internal const int Blocks = 12;
    internal const int Peaks = 16;
    internal const int PeakCount = 32;

    private readonly MemoryMappedFile _file;
    private readonly MemoryMappedViewAccessor _view;
    private readonly byte* _memory;

    private EqLink(FileStream file)
    {
        _file = MemoryMappedFile.CreateFromFile(file, null, 0, MemoryMappedFileAccess.ReadWrite, HandleInheritability.None, leaveOpen: false);
        _view = _file.CreateViewAccessor(0, Size, MemoryMappedFileAccess.ReadWrite);
        _view.SafeMemoryMappedViewHandle.AcquirePointer(ref _memory);
    }

    /// <returns>Null when the equalizer isn't installed.</returns>
    public static EqLink? TryOpen(string path)
    {
        try
        {
            var file = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete);
            if (file.Length >= Size)
            {
                return new EqLink(file);
            }

            file.Dispose();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Not there, or being installed right now.
        }

        return null;
    }

    /// <summary>Tells the plug-in that the app runs. Without this for a few seconds, sound passes unchanged.</summary>
    /// <param name="now">In <see cref="Environment.TickCount64"/> time, or 0 to say goodbye.</param>
    public void SetAlive(long now) => Volatile.Write(ref *(long*)(_memory + Alive), now);

    public void SetCurve(int curve, IReadOnlyList<double> gains)
    {
        for (var band = 0; band < gains.Count; band++)
        {
            Volatile.Write(ref *(float*)(_memory + Curves + (((curve * gains.Count) + band) * sizeof(float))), (float)gains[band]);
        }
    }

    /// <summary>Sets the curve of the streams whose app isn't known.</summary>
    public void SetFallback(uint curve) => Volatile.Write(ref *(uint*)(_memory + FallbackCurve), curve);

    public void SetStreamCurve(int stream, uint curve) => Volatile.Write(ref Number(stream, Curve), curve);

    public StreamState[] ReadStreams()
    {
        var streams = new StreamState[StreamCount];
        for (var i = 0; i < streams.Length; i++)
        {
            var isOpen = Volatile.Read(ref Number(i, Owner)) != 0;
            var turn = Volatile.Read(ref Number(i, Turn));
            var blocks = Volatile.Read(ref Number(i, Blocks));
            streams[i] = new StreamState(isOpen, turn, blocks, isOpen ? new ReadOnlySpan<float>(_memory + Offset(i, Peaks), PeakCount).ToArray() : []);
        }

        return streams;
    }

    public void Dispose()
    {
        _view.SafeMemoryMappedViewHandle.ReleasePointer();
        _view.Dispose();
        _file.Dispose();
    }

    private static int Offset(int stream, int field) => Streams + (stream * StreamSize) + field;

    private ref uint Number(int stream, int field) => ref *(uint*)(_memory + Offset(stream, field));
}
