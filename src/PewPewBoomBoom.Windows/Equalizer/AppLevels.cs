using System.Runtime.InteropServices;
using PewPewBoomBoom.Windows.Interop;

namespace PewPewBoomBoom.Windows.Equalizer;

/// <summary>Reads how loud each app is right now. Used from one thread.</summary>
public sealed class AppLevels : IDisposable
{
    private const int AllContexts = 23;

    private readonly IMMDeviceEnumerator _devices = (IMMDeviceEnumerator)new MMDeviceEnumerator();
    private readonly List<(int ProcessId, IAudioMeterInformation Meter)> _meters = [];

    /// <summary>Looks for the apps on these outputs.</summary>
    public void Refresh(IEnumerable<string> deviceIds)
    {
        Release();
        foreach (var id in deviceIds)
        {
            // An output or an app can go away at any moment.
            if (_devices.GetDevice(id, out var device) < 0)
            {
                continue;
            }

            if (device.Activate(typeof(IAudioSessionManager2).GUID, AllContexts, 0, out var manager) >= 0)
            {
                Add((IAudioSessionManager2)manager);
                Marshal.ReleaseComObject(manager);
            }

            Marshal.ReleaseComObject(device);
        }
    }

    public IReadOnlyList<(int ProcessId, float Level)> Read()
    {
        var levels = new List<(int, float)>(_meters.Count);
        foreach (var (process, meter) in _meters)
        {
            if (meter.GetPeakValue(out var level) >= 0)
            {
                levels.Add((process, level));
            }
        }

        return levels;
    }

    public void Dispose()
    {
        Release();
        Marshal.ReleaseComObject(_devices);
    }

    private void Add(IAudioSessionManager2 manager)
    {
        if (manager.GetSessionEnumerator(out var sessions) < 0)
        {
            return;
        }

        _ = sessions.GetCount(out var count);
        for (var i = 0; i < count; i++)
        {
            if (sessions.GetSession(i, out var session) >= 0)
            {
                _ = ((IAudioSessionControl2)session).GetProcessId(out var process);
                _meters.Add((process, (IAudioMeterInformation)session));
            }
        }

        Marshal.ReleaseComObject(sessions);
    }

    private void Release()
    {
        foreach (var (_, meter) in _meters)
        {
            Marshal.ReleaseComObject(meter);
        }

        _meters.Clear();
    }
}
