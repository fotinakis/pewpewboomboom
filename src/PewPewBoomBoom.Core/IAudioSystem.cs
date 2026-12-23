namespace PewPewBoomBoom.Core;

/// <summary>
/// The Windows audio features the mixer uses. All methods are called from one thread.
/// <see cref="Changed"/> may be raised from any thread.
/// </summary>
public interface IAudioSystem : IDisposable
{
    /// <summary>Devices, defaults or sessions changed.</summary>
    event Action? Changed;

    AudioSnapshot Capture();

    /// <summary>Makes a device the Windows default for every role.</summary>
    void SetDefaultDevice(string deviceId);

    void SetDeviceVolume(string deviceId, float volume, bool muted);

    /// <summary>Sets a session from the latest <see cref="Capture"/>. A session that has gone is ignored.</summary>
    void SetSessionVolume(string sessionInstanceId, float volume, bool muted);

    /// <summary>Chooses the output for a process, or null to follow the Windows default.</summary>
    void SetProcessDevice(int processId, string? deviceId);
}
