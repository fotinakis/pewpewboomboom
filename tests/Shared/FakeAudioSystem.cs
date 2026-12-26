using System.IO;
using PewPewBoomBoom.Core;
using PewPewBoomBoom.Core.Eq;

namespace PewPewBoomBoom.Tests;

/// <summary>A small stand-in for Windows audio. Apps with a chosen device play there, the rest follow the default.</summary>
internal sealed class FakeAudioSystem : IAudioSystem
{
    public event Action? Changed;

    public List<AudioDevice> Devices { get; } = [];

    public List<AudioSession> Sessions { get; } = [];

    public Dictionary<int, string?> Routes { get; } = [];

    public string? DefaultRender { get; set; }

    public string? DefaultCapture { get; set; }

    public bool RoutingAvailable { get; set; } = true;

    public Exception? CaptureError { get; set; }

    public List<string> Log { get; } = [];

    public bool IsDisposed { get; private set; }

    public AudioDevice AddDevice(string id, string? name = null, DeviceFlow flow = DeviceFlow.Render, DeviceKind kind = DeviceKind.Other, bool isVirtual = false, Guid? container = null)
    {
        var device = new AudioDevice(id, name ?? id, $"{name ?? id} (Test)", flow, true, kind, isVirtual, container);
        Devices.Add(device);
        if (flow == DeviceFlow.Render)
        {
            DefaultRender ??= id;
        }
        else
        {
            DefaultCapture ??= id;
        }

        return device;
    }

    public void AddApp(int processId, string key, bool playing = true, float volume = 1)
    {
        Sessions.Add(new AudioSession($"{key}/{processId}", DefaultRender!, processId, key, char.ToUpperInvariant(key[0]) + key[1..^4], false, playing, volume, false));
        Routes[processId] = null;
    }

    public AudioSession App(string key) => Sessions.First(s => s.AppKey == key);

    public void Change(string id, Func<AudioDevice, AudioDevice> change) => Devices[Devices.FindIndex(d => d.Id == id)] = change(Devices.First(d => d.Id == id));

    public void RaiseChanged() => Changed?.Invoke();

    public AudioSnapshot Capture() => CaptureError is not null
        ? throw CaptureError
        : new([.. Devices], [.. Sessions], [DefaultRender, DefaultRender, DefaultRender], [DefaultCapture, DefaultCapture, DefaultCapture], RoutingAvailable ? new Dictionary<int, string?>(Routes) : null);

    public void SetDefaultDevice(string deviceId)
    {
        Log.Add($"default {deviceId}");
        if (Devices.First(d => d.Id == deviceId).Flow == DeviceFlow.Render)
        {
            DefaultRender = deviceId;
            Move();
        }
        else
        {
            DefaultCapture = deviceId;
        }
    }

    public void SetDeviceVolume(string deviceId, float volume, bool muted)
    {
        Log.Add($"level {deviceId}");
        Change(deviceId, d => d with { Volume = volume, IsMuted = muted });
    }

    public void SetSessionVolume(string sessionInstanceId, float volume, bool muted)
    {
        Log.Add($"session {sessionInstanceId}");
        var index = Sessions.FindIndex(s => s.InstanceId == sessionInstanceId);
        Sessions[index] = Sessions[index] with { Volume = volume, IsMuted = muted };
    }

    public void SetProcessDevice(int processId, string? deviceId)
    {
        Log.Add($"route {processId} {deviceId}");
        Routes[processId] = deviceId;
        Move();
    }

    public void Dispose() => IsDisposed = true;

    private void Move()
    {
        for (var i = 0; i < Sessions.Count; i++)
        {
            Sessions[i] = Sessions[i] with { DeviceId = Routes.GetValueOrDefault(Sessions[i].ProcessId) ?? DefaultRender! };
        }
    }
}

internal sealed class FakeEqualizer : IEqualizer
{
    public event Action? Changed;

    public EqSupport Support { get; private set; } = EqSupport.Ready;

    public EqPlan? Plan { get; private set; }

    public void Set(EqSupport support)
    {
        Support = support;
        Changed?.Invoke();
    }

    public EqSupport SupportFor(string deviceId) => Support;

    public void Apply(EqPlan plan) => Plan = plan;

    public void Dispose()
    {
    }
}

internal sealed class FakeExtras : IDeviceExtras
{
    public event Action? Changed;

    public IReadOnlyList<DeviceExtraState> States { get; private set; } = [];

    public IReadOnlyCollection<string> CompanionProcesses { get; init; } = [];

    public Task Ready { get; init; } = Task.CompletedTask;

    public bool IsStarted { get; private set; }

    public void Set(params DeviceExtraState[] states)
    {
        States = states;
        Changed?.Invoke();
    }

    public void Start() => IsStarted = true;

    public void Dispose()
    {
    }
}

internal sealed class MemoryStore(MixerSettings? settings = null) : ISettingsStore
{
    /// <summary>How many of the next loads or saves fail, as with a file another program has open.</summary>
    public int Failures { get; set; }

    public MixerSettings? Saved { get; private set; }

    public MixerSettings Load()
    {
        ThrowIfLocked();
        return settings ?? new MixerSettings();
    }

    public void Save(MixerSettings settings)
    {
        ThrowIfLocked();
        Saved = settings;
    }

    private void ThrowIfLocked()
    {
        if (Failures > 0)
        {
            Failures--;
            throw new IOException("Locked.");
        }
    }
}

internal sealed class ManualTime : TimeProvider
{
    private DateTimeOffset _now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override DateTimeOffset GetUtcNow() => _now;

    public override long GetTimestamp() => _now.Ticks;

    public void Advance(double seconds) => _now += TimeSpan.FromSeconds(seconds);
}
