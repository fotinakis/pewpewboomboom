using System.Collections.Concurrent;
using Microsoft.Win32;
using PewPewBoomBoom.Core;
using PewPewBoomBoom.Core.Eq;

namespace PewPewBoomBoom.Windows.Equalizer;

/// <summary>Equalizes through the plug-in in Windows' audio engine. A thread of its own finds out whose sound each stream is.</summary>
public sealed class PluginEqualizer : IEqualizer
{
    /// <summary>How long an answer about an output holds. Drivers and Windows' settings can change it at any time.</summary>
    private const long SupportLifetime = 1500;

    private const long SessionsLifetime = 1000;
    private static readonly TimeSpan Idle = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan Watching = TimeSpan.FromMilliseconds(50);
    private static readonly TimeSpan Searching = TimeSpan.FromMilliseconds(20);

    private static readonly ChannelId[] Curves = [ChannelId.Master, ChannelId.Game, ChannelId.Chat, ChannelId.Aux];

    private readonly RegistryKey _machine;
    private readonly string _linkPath;
    private readonly Action<Exception> _failed;
    private readonly ConcurrentDictionary<string, (EqSupport Support, long Time)> _support = [];
    private readonly AutoResetEvent _wake = new(false);
    private readonly Thread _thread;
    private volatile EqPlan? _plan;
    private volatile bool _isClosing;

    public PluginEqualizer(RegistryKey machine, string folder, Action<Exception> failed)
    {
        _machine = machine;
        _linkPath = Path.Combine(folder, EqPlugin.LinkName);
        _failed = failed;
        _thread = new Thread(Run) { IsBackground = true, Name = "Equalizer" };
        _thread.Start();
    }

    public event Action? Changed;

    public EqSupport SupportFor(string deviceId)
    {
        var now = Environment.TickCount64;
        if (_support.TryGetValue(deviceId, out var known) && now - known.Time < SupportLifetime)
        {
            return known.Support;
        }

        var support = OutputEffects.Read(_machine, deviceId)?.Support(EqInstaller.InstalledVersion(_machine)) ?? EqSupport.Unavailable;
        _support[deviceId] = (support, now);
        return support;
    }

    /// <summary>Looks again at once, such as after installing.</summary>
    public void Recheck()
    {
        _support.Clear();
        Changed?.Invoke();
        _wake.Set();
    }

    public void Apply(EqPlan plan)
    {
        _plan = plan;
        _wake.Set();
    }

    public void Dispose()
    {
        _isClosing = true;
        _wake.Set();
        _thread.Join(TimeSpan.FromSeconds(2));
        _wake.Dispose();
    }

    private void Run()
    {
        while (!_isClosing)
        {
            try
            {
                using var link = EqLink.TryOpen(_linkPath);
                if (link is not null)
                {
                    Follow(link);
                }
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                // The audio service can restart, and devices come and go.
                _failed(exception);
            }

            if (!_isClosing)
            {
                _wake.WaitOne(Idle);
            }
        }
    }

    private void Follow(EqLink link)
    {
        using var levels = new AppLevels();
        var matcher = new StreamMatcher();
        long? sessionsRead = null;
        try
        {
            while (!_isClosing)
            {
                var wait = Idle;
                if (_plan is { } plan)
                {
                    var now = Environment.TickCount64;
                    Write(link, plan);
                    link.SetAlive(now);

                    // With every curve flat it makes no difference whose sound a stream is.
                    if (plan.Gains.Values.Any(gains => gains.Any(g => g != 0)))
                    {
                        var isSearching = matcher.Look(link.ReadStreams(), now);
                        if (isSearching)
                        {
                            if (sessionsRead is null || now - sessionsRead > SessionsLifetime)
                            {
                                levels.Refresh(plan.Apps.Select(a => a.DeviceId).Distinct());
                                sessionsRead = now;
                            }

                            // Read in this order, so that the block behind a level is in the history already.
                            var current = levels.Read();
                            var streams = link.ReadStreams();
                            matcher.Look(streams, now);
                            matcher.Compare(streams, current.Where(l => l.ProcessId != Environment.ProcessId));
                        }

                        Assign(link, plan, matcher);
                        wait = isSearching ? Searching : Watching;
                    }
                }

                _wake.WaitOne(wait);
            }
        }
        finally
        {
            link.SetAlive(0);
        }
    }

    private static void Write(EqLink link, EqPlan plan)
    {
        for (var i = 0; i < Curves.Length; i++)
        {
            link.SetCurve(i, plan.Gains[Curves[i]]);
        }
    }

    private static void Assign(EqLink link, EqPlan plan, StreamMatcher matcher)
    {
        var channels = plan.Apps.GroupBy(a => a.ProcessId).ToDictionary(g => g.Key, g => g.First().Channel);
        for (var i = 0; i < matcher.Processes.Count; i++)
        {
            if (matcher.Processes[i] is { } process)
            {
                // An app that the mixer leaves alone keeps its sound.
                link.SetStreamCurve(i, channels.TryGetValue(process, out var channel) ? CurveOf(channel) : FlatCurve);
            }
        }

        link.SetFallback(matcher.Fallback(plan.Apps) is { } only ? CurveOf(only) : EqLink.None);
    }

    /// <summary>A curve that doesn't exist, which the plug-in takes as flat.</summary>
    private const uint FlatCurve = EqLink.CurveCount;

    private static uint CurveOf(ChannelId channel) => (uint)Array.IndexOf(Curves, channel);
}
