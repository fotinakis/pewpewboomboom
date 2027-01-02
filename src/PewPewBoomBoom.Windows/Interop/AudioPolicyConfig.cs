using System.Runtime.InteropServices;

namespace PewPewBoomBoom.Windows.Interop;

/// <summary>
/// The per-app output choice behind Windows' own Volume Mixer page. Microsoft doesn't document it, so everything
/// that depends on it is here. The rest of the app works when it is missing.
/// </summary>
internal sealed unsafe partial class AudioPolicyConfig : IDisposable
{
    private const string ClassName = "Windows.Media.Internal.AudioPolicyConfig";
    private const string DevicePrefix = @"\\?\SWD#MMDEVAPI#";
    private const string RenderSuffix = "#{e6327cad-dcec-4949-ae8a-991e976a79d2}";

    // IUnknown (3) + IInspectable (3) + 19 methods the app doesn't use.
    private const int SetSlot = 25;
    private const int GetSlot = 26;

    private static readonly Guid[] InterfaceIds =
    [
        new("AB3D4648-E242-459F-B02F-541C70306324"), // Windows 10 21H2 and later
        new("2A59116D-6C4F-45E0-A74F-707E3FEF9258"), // Earlier Windows 10
    ];

    private IntPtr _factory;

    private AudioPolicyConfig(IntPtr factory) => _factory = factory;

    /// <returns>Null when this version of Windows doesn't have it.</returns>
    public static AudioPolicyConfig? TryCreate()
    {
        var name = CreateString(ClassName);
        try
        {
            foreach (var id in InterfaceIds)
            {
                if (RoGetActivationFactory(name, id, out var factory) >= 0)
                {
                    return new AudioPolicyConfig(factory);
                }
            }

            return null;
        }
        finally
        {
            _ = WindowsDeleteString(name);
        }
    }

    public IReadOnlyDictionary<int, string?> GetDevices(IEnumerable<int> processIds) => processIds.ToDictionary(id => id, GetDevice);

    public string? GetDevice(int processId)
    {
        if (_factory == 0 || processId <= 0)
        {
            return null;
        }

        IntPtr value = 0;
        var get = (delegate* unmanaged[Stdcall]<IntPtr, uint, int, int, IntPtr*, int>)(*(void***)_factory)[GetSlot];
        if (get(_factory, (uint)processId, 0, 1, &value) < 0 || value == 0)
        {
            return null;
        }

        try
        {
            var raw = WindowsGetStringRawBuffer(value, out var length);
            if (raw is null || length == 0 || length > int.MaxValue)
            {
                return null;
            }

            var text = new string(raw, 0, (int)length);
            return text.StartsWith(DevicePrefix, StringComparison.OrdinalIgnoreCase) && text.LastIndexOf('#') is var end && end > DevicePrefix.Length
                ? text[DevicePrefix.Length..end]
                : null;
        }
        finally
        {
            _ = WindowsDeleteString(value);
        }
    }

    public void SetDevice(int processId, string? deviceId)
    {
        if (_factory == 0 || processId <= 0)
        {
            return;
        }

        var value = deviceId is null ? 0 : CreateString(DevicePrefix + deviceId + RenderSuffix);
        try
        {
            var set = (delegate* unmanaged[Stdcall]<IntPtr, uint, int, int, IntPtr, int>)(*(void***)_factory)[SetSlot];
            for (var role = 0; role < 3; role++)
            {
                // Refused when the process has just closed.
                _ = set(_factory, (uint)processId, 0, role, value);
            }
        }
        finally
        {
            _ = WindowsDeleteString(value);
        }
    }

    public void Dispose()
    {
        if (_factory != 0)
        {
            Marshal.Release(_factory);
            _factory = 0;
        }
    }

    private static IntPtr CreateString(string text)
    {
        Marshal.ThrowExceptionForHR(WindowsCreateString(text, (uint)text.Length, out var value));
        return value;
    }

    [LibraryImport("combase.dll")]
    private static partial int RoGetActivationFactory(IntPtr className, in Guid interfaceId, out IntPtr factory);

    [LibraryImport("combase.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int WindowsCreateString(string text, uint length, out IntPtr value);

    [LibraryImport("combase.dll")]
    private static partial int WindowsDeleteString(IntPtr value);

    [LibraryImport("combase.dll")]
    private static partial char* WindowsGetStringRawBuffer(IntPtr value, out uint length);
}
