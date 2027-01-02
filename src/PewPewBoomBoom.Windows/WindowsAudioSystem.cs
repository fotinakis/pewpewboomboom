using System.Runtime.InteropServices;
using PewPewBoomBoom.Core;
using PewPewBoomBoom.Windows.Interop;

namespace PewPewBoomBoom.Windows;

/// <summary>Reads and changes Windows audio through Core Audio.</summary>
public sealed class WindowsAudioSystem : IAudioSystem
{
    private const int Active = 1;
    private const int AllContexts = 23;
    private const int SessionPlaying = 1;
    private const int SessionExpired = 2;

    private static readonly PropertyKey FriendlyName = new("A45C254E-DF1C-4EFD-8020-67D146A850E0", 14);
    private static readonly PropertyKey Description = new("A45C254E-DF1C-4EFD-8020-67D146A850E0", 2);
    private static readonly PropertyKey Enumerator = new("A45C254E-DF1C-4EFD-8020-67D146A850E0", 24);
    private static readonly PropertyKey FormFactor = new("1DA5D803-D492-4EDD-8C23-E0C0FFEE7F0E", 0);

    /// <summary>Windows gives this id to everything built into the PC, so it doesn't identify a product.</summary>
    private static readonly Guid ComputerContainer = new("00000000-0000-0000-FFFF-FFFFFFFFFFFF");

    private static readonly Guid ChangeContext = new("6F0C1C39-52A4-4C39-9D0E-0B6B3E0A7F11");

    private readonly IMMDeviceEnumerator _enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
    private readonly Notifications _notifications;
    private readonly Dictionary<string, Endpoint> _endpoints = [];
    private readonly Dictionary<string, ISimpleAudioVolume> _sessionVolumes = [];
    private readonly ProcessNames _processes = new();
    private readonly AudioPolicyConfig? _policy = AudioPolicyConfig.TryCreate();

    public WindowsAudioSystem()
    {
        _notifications = new Notifications(() => Changed?.Invoke());
        Marshal.ThrowExceptionForHR(_enumerator.RegisterEndpointNotificationCallback(_notifications));
    }

    public event Action? Changed;

    public AudioSnapshot Capture()
    {
        ReleaseSessions();
        var devices = new List<AudioDevice>();
        var sessions = new List<AudioSession>();
        var active = new HashSet<string>();

        foreach (var flow in Enum.GetValues<DeviceFlow>())
        {
            Marshal.ThrowExceptionForHR(_enumerator.EnumAudioEndpoints((int)flow, Active, out var collection));
            try
            {
                Marshal.ThrowExceptionForHR(collection.GetCount(out var count));
                for (var i = 0; i < count; i++)
                {
                    // A device can disappear while the list is being read.
                    if (collection.Item(i, out var device) < 0)
                    {
                        continue;
                    }

                    try
                    {
                        if (device.GetId(out var id) < 0)
                        {
                            continue;
                        }

                        if (!_endpoints.TryGetValue(id, out var endpoint))
                        {
                            if (Endpoint.TryOpen(id, flow, device, _notifications) is not { } opened)
                            {
                                continue;
                            }

                            _endpoints[id] = endpoint = opened;
                        }

                        if (endpoint.Read() is { } current)
                        {
                            active.Add(id);
                            devices.Add(current);
                            ReadSessions(endpoint, sessions);
                        }
                    }
                    finally
                    {
                        Marshal.ReleaseComObject(device);
                    }
                }
            }
            finally
            {
                Marshal.ReleaseComObject(collection);
            }
        }

        foreach (var gone in _endpoints.Keys.Where(id => !active.Contains(id)).ToList())
        {
            _endpoints[gone].Close(_notifications);
            _endpoints.Remove(gone);
        }

        var processIds = sessions.Select(s => s.ProcessId).ToHashSet();
        _processes.KeepOnly(processIds);
        return new AudioSnapshot(
            devices,
            sessions,
            Defaults(DeviceFlow.Render),
            Defaults(DeviceFlow.Capture),
            _policy?.GetDevices(processIds.Where(id => id != 0)));
    }

    public void SetDefaultDevice(string deviceId)
    {
        var policy = (IPolicyConfig)new PolicyConfigClient();
        try
        {
            for (var role = 0; role < 3; role++)
            {
                // Refused when the device has just gone. The next pass picks another.
                _ = policy.SetDefaultEndpoint(deviceId, role);
            }
        }
        finally
        {
            Marshal.ReleaseComObject(policy);
        }
    }

    public void SetDeviceVolume(string deviceId, float volume, bool muted)
    {
        if (_endpoints.TryGetValue(deviceId, out var endpoint))
        {
            SetLevel(muted, mute => endpoint.Volume.SetMute(mute, ChangeContext), () => endpoint.Volume.SetMasterVolumeLevelScalar(volume, ChangeContext));
        }
    }

    public void SetSessionVolume(string sessionInstanceId, float volume, bool muted)
    {
        if (_sessionVolumes.TryGetValue(sessionInstanceId, out var session))
        {
            SetLevel(muted, mute => session.SetMute(mute, ChangeContext), () => session.SetMasterVolume(volume, ChangeContext));
        }
    }

    public void SetProcessDevice(int processId, string? deviceId) => _policy?.SetDevice(processId, deviceId);

    public void Dispose()
    {
        _ = _enumerator.UnregisterEndpointNotificationCallback(_notifications);
        ReleaseSessions();
        foreach (var endpoint in _endpoints.Values)
        {
            endpoint.Close(_notifications);
        }

        _endpoints.Clear();
        _policy?.Dispose();
        Marshal.ReleaseComObject(_enumerator);
    }

    /// <summary>
    /// Mutes first and unmutes last, so no moment is louder than intended. Errors mean that the device or app has just
    /// gone.
    /// </summary>
    private static void SetLevel(bool muted, Func<int, int> setMute, Func<int> setVolume)
    {
        if (muted)
        {
            _ = setMute(1);
        }

        _ = setVolume();
        if (!muted)
        {
            _ = setMute(0);
        }
    }

    private string?[] Defaults(DeviceFlow flow)
    {
        var ids = new string?[3];
        for (var role = 0; role < ids.Length; role++)
        {
            if (_enumerator.GetDefaultAudioEndpoint((int)flow, role, out var device) >= 0)
            {
                _ = device.GetId(out var id);
                ids[role] = id;
                Marshal.ReleaseComObject(device);
            }
        }

        return ids;
    }

    private void ReadSessions(Endpoint endpoint, List<AudioSession> sessions)
    {
        if (endpoint.Sessions.GetSessionEnumerator(out var enumerator) < 0)
        {
            return;
        }

        try
        {
            _ = enumerator.GetCount(out var count);
            for (var i = 0; i < count; i++)
            {
                if (enumerator.GetSession(i, out var session) < 0)
                {
                    continue;
                }

                if (session is not IAudioSessionControl2 control
                    || session is not ISimpleAudioVolume volume
                    || control.GetState(out var state) < 0 || state == SessionExpired
                    || control.GetSessionInstanceIdentifier(out var id) < 0
                    || volume.GetMasterVolume(out var level) < 0
                    || volume.GetMute(out var muted) < 0
                    || !_sessionVolumes.TryAdd(id, volume))
                {
                    Marshal.ReleaseComObject(session);
                    continue;
                }

                // GetProcessId returns a success code other than S_OK for sessions shared by several processes.
                _ = control.GetProcessId(out var processId);
                var isSystem = control.IsSystemSoundsSession() == 0;
                var (key, name, path) = isSystem ? (null, "", null) : _processes.Get(processId);
                sessions.Add(new AudioSession(id, endpoint.Id, processId, key, name, isSystem, state == SessionPlaying, level, muted != 0, path));
            }
        }
        finally
        {
            Marshal.ReleaseComObject(enumerator);
        }
    }

    private void ReleaseSessions()
    {
        foreach (var session in _sessionVolumes.Values)
        {
            Marshal.ReleaseComObject(session);
        }

        _sessionVolumes.Clear();
    }

    private sealed class Endpoint
    {
        private readonly AudioDevice _description;

        private Endpoint(AudioDevice description, IAudioEndpointVolume volume, IAudioSessionManager2 sessions)
        {
            _description = description;
            Volume = volume;
            Sessions = sessions;
        }

        public string Id => _description.Id;

        public IAudioEndpointVolume Volume { get; }

        public IAudioSessionManager2 Sessions { get; }

        public static Endpoint? TryOpen(string id, DeviceFlow flow, IMMDevice device, IAudioSessionNotification notifications)
        {
            if (device.OpenPropertyStore(0, out var store) < 0)
            {
                return null;
            }

            AudioDevice description;
            try
            {
                var fullName = ReadString(store, FriendlyName) ?? id;
                var container = ReadGuid(store, PropertyKey.Container);
                description = new AudioDevice(
                    id,
                    ReadString(store, Description) ?? fullName,
                    fullName,
                    flow,
                    IsActive: true,
                    KindOf(ReadUInt(store, FormFactor)),
                    IsVirtual: ReadString(store, Enumerator) is "ROOT",
                    container == ComputerContainer ? null : container);
            }
            finally
            {
                Marshal.ReleaseComObject(store);
            }

            if (device.Activate(typeof(IAudioEndpointVolume).GUID, AllContexts, 0, out var volume) < 0)
            {
                return null;
            }

            if (device.Activate(typeof(IAudioSessionManager2).GUID, AllContexts, 0, out var sessions) < 0)
            {
                Marshal.ReleaseComObject(volume);
                return null;
            }

            var manager = (IAudioSessionManager2)sessions;
            _ = manager.RegisterSessionNotification(notifications);

            // Windows only reports new sessions after the list has been read once.
            if (manager.GetSessionEnumerator(out var enumerator) >= 0)
            {
                try
                {
                    _ = enumerator.GetCount(out _);
                }
                finally
                {
                    Marshal.ReleaseComObject(enumerator);
                }
            }

            return new Endpoint(description, (IAudioEndpointVolume)volume, manager);
        }

        public AudioDevice? Read() =>
            Volume.GetMasterVolumeLevelScalar(out var level) < 0 || Volume.GetMasterVolumeLevel(out var decibels) < 0 || Volume.GetMute(out var muted) < 0
                ? null
                : _description with { Volume = level, VolumeDb = decibels, IsMuted = muted != 0 };

        public void Close(IAudioSessionNotification notifications)
        {
            _ = Sessions.UnregisterSessionNotification(notifications);
            Marshal.ReleaseComObject(Sessions);
            Marshal.ReleaseComObject(Volume);
        }

        // EndpointFormFactor in mmdeviceapi.h.
        private static DeviceKind KindOf(uint? formFactor) => formFactor switch
        {
            3 or 5 => DeviceKind.Headphones,
            1 => DeviceKind.Speakers,
            9 => DeviceKind.Display,
            _ => DeviceKind.Other,
        };

        private static string? ReadString(IPropertyStore store, PropertyKey key)
        {
            const ushort Text = 31;
            return Read(store, key, v => v.Type == Text && v.Pointer != 0 ? Marshal.PtrToStringUni(v.Pointer) : null);
        }

        private static uint? ReadUInt(IPropertyStore store, PropertyKey key)
        {
            const ushort UnsignedInt = 19;
            return Read<uint?>(store, key, v => v.Type == UnsignedInt ? v.UInt : null);
        }

        private static Guid? ReadGuid(IPropertyStore store, PropertyKey key)
        {
            const ushort ClassId = 72;
            return Read<Guid?>(store, key, v => v.Type == ClassId && v.Pointer != 0 ? Marshal.PtrToStructure<Guid>(v.Pointer) : null);
        }

        private static T? Read<T>(IPropertyStore store, PropertyKey key, Func<PropVariant, T?> convert)
        {
            if (store.GetValue(key, out var value) < 0)
            {
                return default;
            }

            try
            {
                return convert(value);
            }
            finally
            {
                _ = PropVariantClear(ref value);
            }
        }

        [DllImport("ole32.dll")]
        private static extern int PropVariantClear(ref PropVariant value);
    }

    /// <summary>Windows calls these on its own threads, where calling back into Core Audio can deadlock.</summary>
    private sealed class Notifications(Action changed) : IMMNotificationClient, IAudioSessionNotification
    {
        public int OnDeviceStateChanged(string id, int state) => Signal();

        public int OnDeviceAdded(string id) => Signal();

        public int OnDeviceRemoved(string id) => Signal();

        public int OnDefaultDeviceChanged(int flow, int role, string? id) => Signal();

        public int OnPropertyValueChanged(string id, PropertyKey key) => 0;

        public int OnSessionCreated(IntPtr session) => Signal();

        private int Signal()
        {
            changed();
            return 0;
        }
    }
}
