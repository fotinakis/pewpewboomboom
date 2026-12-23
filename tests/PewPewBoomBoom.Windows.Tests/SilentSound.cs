using System.Runtime.InteropServices;
using PewPewBoomBoom.Windows.Interop;

namespace PewPewBoomBoom.Tests;

/// <summary>Opens a playing stream from this process that never gets any sound, so there is a real session to work on.</summary>
internal sealed class SilentSound : IDisposable
{
    private readonly IAudioClient _client;

    public SilentSound()
    {
        var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
        Marshal.ThrowExceptionForHR(enumerator.GetDefaultAudioEndpoint(0, 1, out var device));
        Marshal.ThrowExceptionForHR(device.Activate(typeof(IAudioClient).GUID, 23, 0, out var client));
        _client = (IAudioClient)client;
        Marshal.ThrowExceptionForHR(_client.GetMixFormat(out var format));
        Marshal.ThrowExceptionForHR(_client.Initialize(0, 0, 10_000_000, 0, format, 0));
        Marshal.FreeCoTaskMem(format);
        Marshal.ThrowExceptionForHR(_client.Start());
    }

    public void Dispose()
    {
        _ = _client.Stop();
        Marshal.FinalReleaseComObject(_client);
    }

    [ComImport, Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioClient
    {
        [PreserveSig] int Initialize(int shareMode, int flags, long bufferDuration, long period, IntPtr format, IntPtr session);
        void GetBufferSize();
        void GetStreamLatency();
        void GetCurrentPadding();
        void IsFormatSupported();
        [PreserveSig] int GetMixFormat(out IntPtr format);
        void GetDevicePeriod();
        [PreserveSig] int Start();
        [PreserveSig] int Stop();
    }
}
