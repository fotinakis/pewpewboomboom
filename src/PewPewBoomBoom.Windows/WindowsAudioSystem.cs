using System.Runtime.InteropServices;
using PewPewBoomBoom.Core;
using PewPewBoomBoom.Windows.Interop;

namespace PewPewBoomBoom.Windows;

/// <summary>Reads and changes Windows audio through Core Audio.</summary>
public sealed class WindowsAudioSystem : IAudioSystem
{
    private const int Active = 1;
    private const int SessionPlaying = 1;
    private const int SessionExpired = 2;

    private static readonly Guid ChangeContext = new("6F0C1C39-52A4-4C39-9D0E-0B6B3E0A7F11");

    private readonly ComRef<IMMDeviceEnumerator> _enumerator = new((IMMDeviceEnumerator)new MMDeviceEnumerator());
    private readonly Notifications _notifications;
    private readonly Dictionary<string, AudioEndpoint> _endpoints = [];
    private readonly Dictionary<string, ComRef<ISimpleAudioVolume>> _sessionVolumes = [];
    private readonly ProcessNames _processes = new();
    private readonly AudioPolicyConfig? _policy = AudioPolicyConfig.TryCreate();

    public WindowsAudioSystem()
    {
        _notifications = new Notifications(() => Changed?.Invoke());
        Marshal.ThrowExceptionForHR(_enumerator.Value.RegisterEndpointNotificationCallback(_notifications));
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
            Marshal.ThrowExceptionForHR(_enumerator.Value.EnumAudioEndpoints((int)flow, Active, out var rawCollection));
            using var collection = new ComRef<IMMDeviceCollection>(rawCollection);
            Marshal.ThrowExceptionForHR(collection.Value.GetCount(out var count));
            for (var i = 0; i < count; i++)
            {
                // A device can disappear while the list is being read.
                if (collection.Value.Item(i, out var rawDevice) < 0)
                {
                    continue;
                }

                using var device = new ComRef<IMMDevice>(rawDevice);
                if (device.Value.GetId(out var id) < 0)
                {
                    continue;
                }

                if (!_endpoints.TryGetValue(id, out var endpoint))
                {
                    if (AudioEndpoint.TryOpen(id, flow, device.Value, _notifications) is not { } opened)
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
        using var policy = new ComRef<IPolicyConfig>((IPolicyConfig)new PolicyConfigClient());
        for (var role = 0; role < 3; role++)
        {
            // Refused when the device has just gone. The next pass picks another.
            _ = policy.Value.SetDefaultEndpoint(deviceId, role);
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
            SetLevel(muted, mute => session.Value.SetMute(mute, ChangeContext), () => session.Value.SetMasterVolume(volume, ChangeContext));
        }
    }

    public void SetProcessDevice(int processId, string? deviceId) => _policy?.SetDevice(processId, deviceId);

    public void Dispose()
    {
        _ = _enumerator.Value.UnregisterEndpointNotificationCallback(_notifications);
        ReleaseSessions();
        foreach (var endpoint in _endpoints.Values)
        {
            endpoint.Close(_notifications);
        }

        _endpoints.Clear();
        _policy?.Dispose();
        _enumerator.Dispose();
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
            if (_enumerator.Value.GetDefaultAudioEndpoint((int)flow, role, out var rawDevice) >= 0)
            {
                using var device = new ComRef<IMMDevice>(rawDevice);
                _ = device.Value.GetId(out var id);
                ids[role] = id;
            }
        }

        return ids;
    }

    private void ReadSessions(AudioEndpoint endpoint, List<AudioSession> sessions)
    {
        if (endpoint.Sessions.GetSessionEnumerator(out var rawEnumerator) < 0)
        {
            return;
        }

        using var enumerator = new ComRef<IAudioSessionEnumerator>(rawEnumerator);
        _ = enumerator.Value.GetCount(out var count);
        for (var i = 0; i < count; i++)
        {
            if (enumerator.Value.GetSession(i, out var rawSession) < 0)
            {
                continue;
            }

            using var owned = new ComRef<object>(rawSession);
            if (owned.Value is not IAudioSessionControl2 control
                || owned.Value is not ISimpleAudioVolume volume
                || control.GetState(out var state) < 0 || state == SessionExpired
                || control.GetSessionInstanceIdentifier(out var id) < 0
                || volume.GetMasterVolume(out var level) < 0
                || volume.GetMute(out var muted) < 0
                || _sessionVolumes.ContainsKey(id))
            {
                continue;
            }

            _sessionVolumes[id] = new ComRef<ISimpleAudioVolume>((ISimpleAudioVolume)owned.Detach());

            // GetProcessId returns a success code other than S_OK for sessions shared by several processes.
            _ = control.GetProcessId(out var processId);
            var isSystem = control.IsSystemSoundsSession() == 0;
            var (key, name, path) = isSystem ? (null, "", null) : _processes.Get(processId);
            sessions.Add(new AudioSession(id, endpoint.Id, processId, key, name, isSystem, state == SessionPlaying, level, muted != 0, path));
        }
    }

    private void ReleaseSessions()
    {
        foreach (var session in _sessionVolumes.Values)
        {
            session.Dispose();
        }

        _sessionVolumes.Clear();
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
