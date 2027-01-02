using System.Runtime.InteropServices;
using PewPewBoomBoom.Core;
using PewPewBoomBoom.Windows.Interop;

namespace PewPewBoomBoom.Windows;

/// <summary>
/// Drives the native Rust EQ APO via shared memory, writing static channel curves, keeping the fail-open
/// heartbeat alive, and matching APO streams to render channels using Core Audio session meters.
/// </summary>
public sealed class WindowsEqEngine : IEqEngine
{
    private const int ActiveDeviceState = 1;
    private const int SessionPlaying = 1;
    private const int SessionExpired = 2;
    private static readonly TimeSpan WorkerInterval = TimeSpan.FromMilliseconds(50);

    private readonly string _dllPath;
    private readonly string _shmPath;
    private readonly Action<Exception>? _onError;
    private readonly Lock _gate = new();
    private readonly EqStreamMatcher _matcher = new();
    private readonly ManualResetEventSlim _stop = new(false);

    private ApoInstallStatus? _installStatus;
    private EqSharedMemory? _shm;
    private Thread? _worker;
    private Dictionary<string, ChannelId> _appChannels = new(StringComparer.OrdinalIgnoreCase);
    private bool _anyActive;
    private bool _disposed;
    private EqSnapshot _status = new(EqSystemStatus.Disabled, new Dictionary<ChannelId, bool>());

    public WindowsEqEngine(string? dllPath = null, string? shmPath = null, Action<Exception>? onError = null)
    {
        _dllPath = dllPath ?? EqApoConstants.DefaultDllPath;
        _shmPath = shmPath ?? EqApoConstants.DefaultShmPath;
        _onError = onError;
    }

    public EqSnapshot Status
    {
        get
        {
            lock (_gate)
            {
                return _status;
            }
        }
    }

    public void RefreshInstallStatus()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _installStatus = ApoInstaller.InspectStatus(_dllPath, _shmPath);
            if (!_installStatus.IsReady)
            {
                CloseShmLocked();
            }
        }
    }

    public void Sync(
        IReadOnlyDictionary<ChannelId, ResolvedChannelEq> channels,
        IReadOnlyDictionary<ChannelId, string?> targets,
        IReadOnlyDictionary<string, ChannelId> appChannels)
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _appChannels = new Dictionary<string, ChannelId>(appChannels, StringComparer.OrdinalIgnoreCase);
            _installStatus ??= ApoInstaller.InspectStatus(_dllPath, _shmPath);
            var install = _installStatus;

            var installedSet = install.InstalledEndpointGuids.ToHashSet(StringComparer.OrdinalIgnoreCase);
            var pendingSet = install.PendingEndpointGuids.ToHashSet(StringComparer.OrdinalIgnoreCase);

            var channelActive = new Dictionary<ChannelId, bool>();
            var anyActive = false;
            var needsSetup = false;
            var anyUnavailable = false;
            var anyReadyActive = false;

            foreach (var id in Channels.All.Where(c => c.SupportsEq()))
            {
                var eqActive = channels.TryGetValue(id, out var resolved) && resolved.IsActive;
                var guid = targets.TryGetValue(id, out var devId) ? ExtractEndpointGuid(devId) : null;
                var isInstalledOnTarget = guid is not null && installedSet.Contains(guid);
                channelActive[id] = eqActive && install.IsReady && isInstalledOnTarget;

                if (!eqActive)
                {
                    continue;
                }

                anyActive = true;
                if (!install.IsReady)
                {
                    needsSetup = true;
                }
                else if (guid is not null && pendingSet.Contains(guid))
                {
                    needsSetup = true;
                }
                else if (!isInstalledOnTarget)
                {
                    anyUnavailable = true;
                }
                else
                {
                    anyReadyActive = true;
                }
            }

            _anyActive = anyActive && install.IsReady;

            var systemStatus = !anyActive
                ? (install.IsReady ? EqSystemStatus.Ready : EqSystemStatus.Disabled)
                : needsSetup
                    ? EqSystemStatus.NeedsSetup
                    : anyReadyActive
                        ? EqSystemStatus.Ready
                        : anyUnavailable
                            ? EqSystemStatus.Unavailable
                            : EqSystemStatus.NeedsSetup;

            _status = new EqSnapshot(systemStatus, channelActive);

            if (!install.IsReady)
            {
                CloseShmLocked();
                return;
            }

            if (!EnsureShmOpenLocked())
            {
                _status = new EqSnapshot(EqSystemStatus.Unavailable, new Dictionary<ChannelId, bool>());
                return;
            }

            foreach (var id in Channels.All.Where(c => c.SupportsEq()))
            {
                if (channels.TryGetValue(id, out var eq))
                {
                    _shm!.WriteChannel(id, eq);
                }
            }

            _shm!.SetGlobalEnabled(_anyActive);
            if (_anyActive)
            {
                _shm.WriteHeartbeat((ulong)Environment.TickCount64);
                EnsureWorkerStartedLocked();
            }
        }
    }

    public static string? ExtractEndpointGuid(string? deviceId)
    {
        if (string.IsNullOrWhiteSpace(deviceId))
        {
            return null;
        }

        var dot = deviceId.LastIndexOf('.');
        var candidate = dot >= 0 && dot + 1 < deviceId.Length ? deviceId[(dot + 1)..] : deviceId;
        return candidate.StartsWith('{') && candidate.EndsWith('}') ? candidate : null;
    }

    public void Dispose()
    {
        Thread? worker;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _anyActive = false;
            _stop.Set();
            worker = _worker;
            _worker = null;
        }

        worker?.Join(TimeSpan.FromSeconds(1));

        lock (_gate)
        {
            CloseShmLocked();
            _stop.Dispose();
        }
    }

    private bool EnsureShmOpenLocked()
    {
        if (_shm is not null)
        {
            return true;
        }

        try
        {
            _shm = EqSharedMemory.CreateOrOpen(_shmPath, createIfMissing: false);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            _onError?.Invoke(exception);
            return false;
        }
    }

    private void CloseShmLocked()
    {
        if (_shm is null)
        {
            return;
        }

        try
        {
            _shm.SetGlobalEnabled(false);
            _shm.WriteHeartbeat(0);
        }
        catch (Exception exception) when (exception is ObjectDisposedException or IOException)
        {
            // Closing anyway.
        }

        _shm.Dispose();
        _shm = null;
    }

    private void EnsureWorkerStartedLocked()
    {
        if (_worker is { IsAlive: true })
        {
            return;
        }

        _worker = new Thread(RunWorker) { IsBackground = true, Name = "EqMatcher" };
        _worker.SetApartmentState(ApartmentState.MTA);
        _worker.Start();
    }

    private void RunWorker()
    {
        ComRef<IMMDeviceEnumerator>? enumerator = null;
        var processes = new ProcessNames();
        try
        {
            enumerator = new ComRef<IMMDeviceEnumerator>((IMMDeviceEnumerator)new MMDeviceEnumerator());
            while (!_stop.Wait(WorkerInterval))
            {
                try
                {
                    Tick(enumerator.Value, processes);
                }
                catch (Exception exception) when (exception is not OutOfMemoryException)
                {
                    _onError?.Invoke(exception);
                }
            }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            _onError?.Invoke(exception);
        }
        finally
        {
            enumerator?.Dispose();
        }
    }

    private void Tick(IMMDeviceEnumerator enumerator, ProcessNames processes)
    {
        EqSharedMemory? shm;
        Dictionary<string, ChannelId> appChannels;
        bool active;
        lock (_gate)
        {
            shm = _shm;
            active = _anyActive;
            appChannels = _appChannels;
        }

        if (shm is null || !active)
        {
            return;
        }

        var nowMs = (ulong)Environment.TickCount64;
        shm.WriteHeartbeat(nowMs);

        var streams = shm.ReadStreams();
        if (streams.Count == 0)
        {
            return;
        }

        var samples = ReadRenderSessionMeters(enumerator, processes, appChannels);
        var assignments = _matcher.Match(streams, samples, appChannels, nowMs);
        foreach (var (slotIndex, channel) in assignments)
        {
            shm.AssignStreamChannel(slotIndex, channel);
        }
    }

    private static List<SessionMeterSample> ReadRenderSessionMeters(
        IMMDeviceEnumerator enumerator,
        ProcessNames processes,
        Dictionary<string, ChannelId> appChannels)
    {
        List<SessionMeterSample> samples = [];
        var seenPids = new HashSet<int>();
        if (enumerator.EnumAudioEndpoints((int)DeviceFlow.Render, ActiveDeviceState, out var rawCollection) < 0)
        {
            return samples;
        }

        using var collection = new ComRef<IMMDeviceCollection>(rawCollection);
        if (collection.Value.GetCount(out var deviceCount) < 0)
        {
            return samples;
        }

        var sessionMgrIid = typeof(IAudioSessionManager2).GUID;
        for (var i = 0; i < deviceCount; i++)
        {
            if (collection.Value.Item(i, out var rawDevice) < 0)
            {
                continue;
            }

            using var device = new ComRef<IMMDevice>(rawDevice);
            if (device.Value.GetId(out var deviceId) < 0)
            {
                continue;
            }

            var guid = ExtractEndpointGuid(deviceId);
            var endpointHash = guid is null ? 0UL : EqApoConstants.Fnv1a64Lowercase(guid);
            if (device.Value.Activate(sessionMgrIid, 0x17, IntPtr.Zero, out var rawMgr) < 0)
            {
                continue;
            }

            using var mgr = new ComRef<IAudioSessionManager2>((IAudioSessionManager2)rawMgr);
            if (mgr.Value.GetSessionEnumerator(out var rawEnum) < 0)
            {
                continue;
            }

            using var sessions = new ComRef<IAudioSessionEnumerator>(rawEnum);
            _ = sessions.Value.GetCount(out var sessionCount);
            for (var s = 0; s < sessionCount; s++)
            {
                if (sessions.Value.GetSession(s, out var rawSession) < 0)
                {
                    continue;
                }

                using var owned = new ComRef<object>(rawSession);
                if (owned.Value is not IAudioSessionControl2 control
                    || owned.Value is not IAudioMeterInformation meter
                    || control.GetState(out var state) < 0
                    || state == SessionExpired
                    || control.IsSystemSoundsSession() == 0)
                {
                    continue;
                }

                _ = control.GetProcessId(out var pid);
                if (pid == 0)
                {
                    continue;
                }

                seenPids.Add(pid);
                var (appKey, _, _) = processes.Get(pid);
                if (appKey is null)
                {
                    continue;
                }

                var channel = appChannels.TryGetValue(appKey, out var ch) ? ch : ChannelId.Master;
                _ = meter.GetPeakValue(out var peak);
                samples.Add(new SessionMeterSample(deviceId, endpointHash, appKey, channel, peak, state == SessionPlaying));
            }
        }

        processes.KeepOnly(seenPids);
        return samples;
    }
}
