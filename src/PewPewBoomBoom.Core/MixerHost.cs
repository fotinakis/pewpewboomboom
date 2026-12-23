using System.Collections.Concurrent;
using System.Diagnostics;

namespace PewPewBoomBoom.Core;

/// <summary>
/// Runs a <see cref="MixerEngine"/> on its own thread. It wakes for user actions and Windows or device changes,
/// and checks on a slow timer in case something was missed.
/// </summary>
public sealed class MixerHost : IDisposable
{
    private static readonly TimeSpan IdleInterval = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan FollowUpInterval = TimeSpan.FromMilliseconds(15);
    private static readonly TimeSpan FollowUpDuration = TimeSpan.FromMilliseconds(800);
    private static readonly TimeSpan SaveDelay = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan RetryInterval = TimeSpan.FromMilliseconds(500);
    private const int FailuresBeforeReopening = 3;

    private readonly Func<IAudioSystem> _createAudio;
    private readonly ISettingsStore _store;
    private readonly IReadOnlyList<IDeviceExtras> _extras;
    private readonly BlockingCollection<Action<MixerEngine>?> _work = [];
    private readonly Thread _thread;
    private int _wakePending;
    private MixerView? _last;

    /// <param name="createAudio">Called on the mixer's thread, which then owns the result.</param>
    public MixerHost(Func<IAudioSystem> createAudio, ISettingsStore store, IEnumerable<IDeviceExtras> extras)
    {
        _createAudio = createAudio;
        _store = store;
        _extras = [.. extras];
        _thread = new Thread(Run) { IsBackground = true, Name = "Mixer" };
    }

    /// <summary>Raised on the mixer's thread when there is something new to show.</summary>
    public event Action<MixerView>? ViewChanged;

    /// <summary>Raised on the mixer's thread. The mixer keeps running.</summary>
    public event Action<Exception>? Failed;

    public void Start() => _thread.Start();

    public void Post(Action<MixerEngine> action)
    {
        try
        {
            _work.Add(action);
        }
        catch (InvalidOperationException)
        {
            // Shutting down.
        }
    }

    public void Dispose()
    {
        if (!_work.IsAddingCompleted)
        {
            _work.CompleteAdding();
            if (_thread.IsAlive)
            {
                _thread.Join(TimeSpan.FromSeconds(5));
            }
        }
    }

    private void Wake()
    {
        if (Interlocked.Exchange(ref _wakePending, 1) == 0)
        {
            try
            {
                _work.Add(null);
            }
            catch (InvalidOperationException)
            {
                // Shutting down.
            }
        }
    }

    private void Run()
    {
        var saved = _store.Load();
        var settings = saved;
        foreach (var extra in _extras)
        {
            extra.Changed += Wake;
            extra.Start();
        }

        while (!_work.IsCompleted)
        {
            try
            {
                using var audio = _createAudio();
                var engine = new MixerEngine(audio, settings, _extras);
                audio.Changed += Wake;
                try
                {
                    RunEngine(engine, ref saved);
                }
                finally
                {
                    settings = engine.Settings;
                    audio.Changed -= Wake;
                }
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                // The Windows audio service can be missing for a while, such as right after signing in.
                Failed?.Invoke(exception);
                if (_work.IsAddingCompleted)
                {
                    break;
                }

                Thread.Sleep(RetryInterval);
            }
        }

        foreach (var extra in _extras)
        {
            extra.Changed -= Wake;
        }
    }

    /// <summary>Returns when the host stops, or when the audio system keeps failing and needs to be opened again.</summary>
    private void RunEngine(MixerEngine engine, ref MixerSettings saved)
    {
        var followUp = new Stopwatch();
        var unsaved = new Stopwatch();
        var failures = 0;
        while (failures < FailuresBeforeReopening)
        {
            try
            {
                var view = engine.Reconcile();
                failures = 0;
                if (engine.MovedSound)
                {
                    followUp.Restart();
                }

                Publish(view);
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                // A device can vanish halfway through. The next pass sees the new state.
                failures++;
                Failed?.Invoke(exception);
            }

            if (!ReferenceEquals(engine.Settings, saved) && !unsaved.IsRunning)
            {
                unsaved.Restart();
            }

            var following = followUp.IsRunning && followUp.Elapsed < FollowUpDuration;
            var wait = following ? FollowUpInterval : unsaved.IsRunning ? SaveDelay : IdleInterval;
            if (_work.TryTake(out var action, wait))
            {
                do
                {
                    if (action is null)
                    {
                        Interlocked.Exchange(ref _wakePending, 0);
                    }
                    else
                    {
                        action(engine);
                    }
                }
                while (_work.TryTake(out action));
            }

            if (!ReferenceEquals(engine.Settings, saved) && (unsaved.Elapsed >= SaveDelay || _work.IsCompleted))
            {
                saved = engine.Settings;
                Save(saved);
                unsaved.Reset();
            }

            if (_work.IsCompleted)
            {
                break;
            }
        }
    }

    private void Save(MixerSettings settings)
    {
        try
        {
            _store.Save(settings);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Failed?.Invoke(exception);
        }
    }

    private void Publish(MixerView view)
    {
        if (!MixerViewComparer.Same(_last, view))
        {
            _last = view;
            ViewChanged?.Invoke(view);
        }
    }
}
