using System.Diagnostics;
using PewPewBoomBoom.Core;
using PewPewBoomBoom.Windows;
using Xunit.Abstractions;

namespace PewPewBoomBoom.Tests;

/// <summary>Checks the adapter against the real Windows audio of this PC. Without sound devices there is nothing to check.</summary>
[Trait("Category", "Integration")]
public sealed class WindowsAudioSystemTests(ITestOutputHelper output) : IDisposable
{
    private readonly WindowsAudioSystem _audio = new();

    private static int ProcessId => Environment.ProcessId;

    private AudioSnapshot WaitFor(Func<AudioSnapshot, bool> condition)
    {
        var watch = Stopwatch.StartNew();
        while (true)
        {
            var snapshot = _audio.Capture();
            if (condition(snapshot))
            {
                output.WriteLine($"after {watch.ElapsedMilliseconds} ms");
                return snapshot;
            }

            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), "Timed out. Sessions: " + string.Join("; ", snapshot.Sessions.Where(s => s.ProcessId == ProcessId).Select(s => $"{snapshot.Devices.First(d => d.Id == s.DeviceId).Name} playing={s.IsPlaying}")));
            Thread.Sleep(5);
        }
    }

    /// <summary>Routes this process. A mixer that is open on this PC undoes that a few times before it gives up, so this insists until the route holds.</summary>
    private void RouteTo(string deviceId)
    {
        for (var attempt = 1; attempt <= 10; attempt++)
        {
            _audio.SetProcessDevice(ProcessId, deviceId);
            var watch = Stopwatch.StartNew();
            while (_audio.Capture().ProcessDevices![ProcessId] == deviceId)
            {
                if (watch.ElapsedMilliseconds > 300)
                {
                    output.WriteLine($"route held on attempt {attempt}");
                    return;
                }

                Thread.Sleep(5);
            }
        }

        Assert.Fail("Another program keeps undoing the route.");
    }

    private static AudioSession? Mine(AudioSnapshot snapshot, string? device = null) =>
        snapshot.Sessions.FirstOrDefault(s => s.ProcessId == ProcessId && s.IsPlaying && (device is null || s.DeviceId == device));

    [Fact]
    public void Lists_devices_and_defaults()
    {
        var watch = Stopwatch.StartNew();
        var snapshot = _audio.Capture();
        output.WriteLine($"first capture {watch.ElapsedMilliseconds} ms");
        watch.Restart();
        for (var i = 0; i < 20; i++)
        {
            snapshot = _audio.Capture();
        }

        output.WriteLine($"capture {watch.ElapsedMilliseconds / 20.0} ms");
        foreach (var d in snapshot.Devices)
        {
            output.WriteLine($"{d.Flow} {d.FullName} [{d.Name}] {d.Kind} virtual={d.IsVirtual} container={d.ContainerId} {d.Volume:F2} {d.VolumeDb:F1}dB");
            Assert.NotEmpty(d.Name);
            Assert.InRange(d.Volume, 0, 1);
        }

        Assert.All(snapshot.DefaultRenderIds.OfType<string>(), id => Assert.Contains(snapshot.Devices, d => d.Id == id && d.Flow == DeviceFlow.Render));
        Assert.Equal(snapshot.Devices.Count, snapshot.Devices.Select(d => d.Id).Distinct().Count());
    }

    [Fact]
    public void Sees_a_new_session_sets_its_volume_and_routes_it()
    {
        var devices = _audio.Capture().Devices.Where(d => d is { Flow: DeviceFlow.Render, IsVirtual: false }).OrderBy(d => d.Kind).ThenByDescending(d => d.ContainerId).ToList();
        if (devices.Count < 2)
        {
            return;
        }

        using var changed = new ManualResetEventSlim();
        _audio.Changed += changed.Set;
        AudioSession session;
        using (new SilentSound())
        {
            Assert.True(changed.Wait(TimeSpan.FromSeconds(5)));
            session = Mine(WaitFor(s => Mine(s) is not null))!;
        }

        Assert.NotNull(session.AppKey);
        Assert.NotEmpty(session.AppName);

        // An open mixer puts its own level back, so this sets the level again until it is seen.
        WaitFor(_ =>
        {
            _audio.SetSessionVolume(session.InstanceId, 0.25f, true);
            var set = _audio.Capture().Sessions.Single(s => s.InstanceId == session.InstanceId);
            return set.IsMuted && Math.Abs(set.Volume - 0.25f) < 0.001f;
        });
        _audio.SetSessionVolume(session.InstanceId, 1, false);

        try
        {
            foreach (var device in devices.Take(2))
            {
                RouteTo(device.Id);
                output.WriteLine($"move to {device.FullName}");

                // Whether a stream moves while it plays is up to the app. This simple one picks its device when it starts.
                using var sound = new SilentSound();
                WaitFor(s => Mine(s, device.Id) is not null);
            }
        }
        finally
        {
            _audio.SetProcessDevice(ProcessId, null);
        }

        Assert.Null(_audio.Capture().ProcessDevices![ProcessId]);
    }

    [Fact]
    public void Audio_policy_config_ignores_calls_after_dispose()
    {
        var policy = PewPewBoomBoom.Windows.Interop.AudioPolicyConfig.TryCreate();
        if (policy is null)
        {
            return;
        }

        Assert.Null(policy.GetDevice(0));
        Assert.Null(policy.GetDevice(-1));
        policy.Dispose();
        Assert.Null(policy.GetDevice(Environment.ProcessId));
        policy.SetDevice(Environment.ProcessId, null);
    }

    public void Dispose() => _audio.Dispose();
}
