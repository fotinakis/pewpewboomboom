using PewPewBoomBoom.Core;
using PewPewBoomBoom.Windows.Interop;

namespace PewPewBoomBoom.Windows;

/// <summary>An open Core Audio endpoint with its volume and session interfaces.</summary>
internal sealed class AudioEndpoint
{
    private const int AllContexts = 23;

    private static readonly PropertyKey FriendlyName = new("A45C254E-DF1C-4EFD-8020-67D146A850E0", 14);
    private static readonly PropertyKey Description = new("A45C254E-DF1C-4EFD-8020-67D146A850E0", 2);
    private static readonly PropertyKey Enumerator = new("A45C254E-DF1C-4EFD-8020-67D146A850E0", 24);
    private static readonly PropertyKey FormFactor = new("1DA5D803-D492-4EDD-8C23-E0C0FFEE7F0E", 0);

    /// <summary>Windows gives this id to everything built into the PC, so it doesn't identify a product.</summary>
    private static readonly Guid ComputerContainer = new("00000000-0000-0000-FFFF-FFFFFFFFFFFF");

    private readonly AudioDevice _description;
    private readonly ComRef<IAudioEndpointVolume> _volume;
    private readonly ComRef<IAudioSessionManager2> _sessions;

    private AudioEndpoint(AudioDevice description, ComRef<IAudioEndpointVolume> volume, ComRef<IAudioSessionManager2> sessions)
    {
        _description = description;
        _volume = volume;
        _sessions = sessions;
    }

    public string Id => _description.Id;

    public IAudioEndpointVolume Volume => _volume.Value;

    public IAudioSessionManager2 Sessions => _sessions.Value;

    public static AudioEndpoint? TryOpen(string id, DeviceFlow flow, IMMDevice device, IAudioSessionNotification notifications)
    {
        if (device.OpenPropertyStore(0, out var rawStore) < 0)
        {
            return null;
        }

        AudioDevice description;
        using (var store = new ComRef<IPropertyStore>(rawStore))
        {
            var fullName = PropertyStoreReader.ReadString(store.Value, FriendlyName) ?? id;
            var container = PropertyStoreReader.ReadGuid(store.Value, PropertyKey.Container);
            description = new AudioDevice(
                id,
                PropertyStoreReader.ReadString(store.Value, Description) ?? fullName,
                fullName,
                flow,
                IsActive: true,
                KindOf(PropertyStoreReader.ReadUInt(store.Value, FormFactor)),
                IsVirtual: PropertyStoreReader.ReadString(store.Value, Enumerator) is "ROOT",
                container == ComputerContainer ? null : container);
        }

        if (device.Activate(typeof(IAudioEndpointVolume).GUID, AllContexts, 0, out var rawVolume) < 0)
        {
            return null;
        }

        using var volume = new ComRef<IAudioEndpointVolume>((IAudioEndpointVolume)rawVolume);
        if (device.Activate(typeof(IAudioSessionManager2).GUID, AllContexts, 0, out var rawSessions) < 0)
        {
            return null;
        }

        using var sessions = new ComRef<IAudioSessionManager2>((IAudioSessionManager2)rawSessions);
        _ = sessions.Value.RegisterSessionNotification(notifications);

        // Windows only reports new sessions after the list has been read once.
        if (sessions.Value.GetSessionEnumerator(out var rawEnumerator) >= 0)
        {
            using var enumerator = new ComRef<IAudioSessionEnumerator>(rawEnumerator);
            _ = enumerator.Value.GetCount(out _);
        }

        return new AudioEndpoint(description, new ComRef<IAudioEndpointVolume>(volume.Detach()), new ComRef<IAudioSessionManager2>(sessions.Detach()));
    }

    public AudioDevice? Read() =>
        Volume.GetMasterVolumeLevelScalar(out var level) < 0 || Volume.GetMasterVolumeLevel(out var decibels) < 0 || Volume.GetMute(out var muted) < 0
            ? null
            : _description with { Volume = level, VolumeDb = decibels, IsMuted = muted != 0 };

    public void Close(IAudioSessionNotification notifications)
    {
        _ = Sessions.UnregisterSessionNotification(notifications);
        _sessions.Dispose();
        _volume.Dispose();
    }

    // EndpointFormFactor in mmdeviceapi.h.
    private static DeviceKind KindOf(uint? formFactor) => formFactor switch
    {
        3 or 5 => DeviceKind.Headphones,
        1 => DeviceKind.Speakers,
        9 => DeviceKind.Display,
        _ => DeviceKind.Other,
    };
}
