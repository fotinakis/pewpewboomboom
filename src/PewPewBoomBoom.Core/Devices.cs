namespace PewPewBoomBoom.Core;

public enum DeviceFlow
{
    Render,
    Capture,
}

/// <summary>What a device looks like, used only to pick a sensible starting order.</summary>
public enum DeviceKind
{
    Headphones,
    Speakers,
    Other,
    Display,
}

/// <summary>A sound device as Windows reports it.</summary>
/// <param name="Id">Windows endpoint id. Names are not unique, so this is the identity.</param>
/// <param name="ContainerId">Groups every part of one physical product, such as a headset's speakers, mic and controls.</param>
public sealed record AudioDevice(
    string Id,
    string Name,
    string FullName,
    DeviceFlow Flow,
    bool IsActive,
    DeviceKind Kind = DeviceKind.Other,
    bool IsVirtual = false,
    Guid? ContainerId = null,
    float Volume = 1f,
    float VolumeDb = 0f,
    bool IsMuted = false);

/// <summary>One stream an app has open on one device.</summary>
/// <param name="AppKey">Lower-case executable name, or null when the process can't be identified.</param>
/// <param name="AppPath">Where the executable is, or null when that isn't known.</param>
public sealed record AudioSession(
    string InstanceId,
    string DeviceId,
    int ProcessId,
    string? AppKey,
    string AppName,
    bool IsSystemSounds,
    bool IsPlaying,
    float Volume,
    bool IsMuted,
    string? AppPath = null);

/// <summary>Everything the mixer needs to know about Windows audio at one moment.</summary>
/// <param name="ProcessDevices">
/// The output chosen for each process with sound, or null for a process that follows the Windows default.
/// The whole map is null when this version of Windows does not offer per-app routing.
/// </param>
public sealed record AudioSnapshot(
    IReadOnlyList<AudioDevice> Devices,
    IReadOnlyList<AudioSession> Sessions,
    IReadOnlyList<string?> DefaultRenderIds,
    IReadOnlyList<string?> DefaultCaptureIds,
    IReadOnlyDictionary<int, string?>? ProcessDevices);
