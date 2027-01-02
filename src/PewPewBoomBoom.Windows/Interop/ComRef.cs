using System.Runtime.InteropServices;

namespace PewPewBoomBoom.Windows.Interop;

/// <summary>Owns one COM object and releases it deterministically when disposed.</summary>
internal sealed class ComRef<T>(T value) : IDisposable where T : class
{
    private T? _value = value;

    public T Value => _value ?? throw new ObjectDisposedException(typeof(T).Name);

    /// <summary>Transfers ownership to the caller without releasing the underlying COM object.</summary>
    public T Detach()
    {
        var value = Value;
        _value = null;
        return value;
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _value, null) is { } value && Marshal.IsComObject(value))
        {
            Marshal.ReleaseComObject(value);
        }
    }
}
