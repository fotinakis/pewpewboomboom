using System.Collections.Concurrent;
using System.Diagnostics;

namespace PewPewBoomBoom.Core;

/// <summary>
/// Runs a <see cref="MixerEngine"/> on its own thread. It wakes for user actions and Windows or device changes,
/// and checks on a slow timer in case something was missed. A turning dial takes a shorter path.
/// </summary>
public sealed class MixerHost : IDisposable
{
    private static readonly TimeSpan IdleInterval = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan FollowUpInterval = TimeSpan.FromMilliseconds(15);
    private static readonly TimeSpan GlideInterval = TimeSpan.FromMilliseconds(10);
    private static readonly TimeSpan FollowUpDuration = TimeSpan.FromMilliseconds(800);
    private static readonly TimeSpan SaveDelay = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan RetryInterval = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan ReadyTimeout = TimeSpan.FromSeconds(1.5);
    private const int FailuresBeforeReopening = 3;
    private const int SaveAttemptsOnExit = 5;

    private readonly Func<IAudioSystem> _createAudio;
    private readonly ISettingsStore _store;
    private readonly IReadOnlyList<IDeviceExtras> _extras;
    private readonly IEqEngine? _eq;
    private readonly BlockingCollection<Action<MixerEngine>?> _work = [];
    private readonly Thread _thread;
    private int _wakePending;
    private int _audioChanged;
    private int _disposed;
    private MixerView? _last;

    /// <param name="createAudio">Called on the mixer's thread, which then owns the result.</param>
    public MixerHost(Func<IAudioSystem> createAudio, ISettingsStore store, IEnumerable<IDeviceExtras> extras, IEqEngine? eq = null)
    {
        _createAudio = createAudio;
        _store = store;
        _extras = [.. extras];
        _eq = eq;
        _thread = new Thread(Run) { IsBackground = true, Name = "Mixer" };
    }

    /// <summary>Raised on the mixer's thread when there is something new to show.</summary>
    public event Action<MixerView>? ViewChanged;

    /// <summary>Raised on the mixer's thread. The mixer keeps running.</summary>
    public event Action<Exception>? Failed;

    public void Start() => _thread.Start();

    public void Post(Action<MixerEngine> action) => Add(action);

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _work.CompleteAdding();
        if (_thread.IsAlive)
        {
            _thread.Join(TimeSpan.FromSeconds(5));
        }

        if (!_thread.IsAlive)
        {
            _work.Dispose();
        }
    }

    private void WakeForAudio()
    {
        Interlocked.Exchange(ref _audioChanged, 1);
        Wake();
    }

    private void Wake()
    {
        if (Interlocked.Exchange(ref _wakePending, 1) == 0)
        {
            Add(null);
        }
    }

    private void Add(Action<MixerEngine>? work)
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        try
        {
            _work.Add(work);
        }
        catch (Exception exception) when (exception is InvalidOperationException or ObjectDisposedException)
        {
            // Shutting down.
        }
    }

    private void Run()
    {
        if (Load() is not { } saved)
        {
            return;
        }

        var settings = saved;
        foreach (var extra in _extras)
        {
            extra.Changed += Wake;
            extra.Start();
        }

        // Without this, sound would go to a headset that is off until it says so.
        Task.WhenAll(_extras.Select(e => e.Ready)).Wait(ReadyTimeout);

        while (!_work.IsCompleted)
        {
            try
            {
                using var audio = _createAudio();
                var engine = new MixerEngine(audio, settings, _extras, eq: _eq);
                audio.Changed += WakeForAudio;
                try
                {
                    RunEngine(engine, ref saved);
                }
                finally
                {
                    settings = engine.Settings;
                    audio.Changed -= WakeForAudio;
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

        if (!ReferenceEquals(settings, saved))
        {
            Save(settings, SaveAttemptsOnExit);
        }
    }

    /// <summary>Returns when the host stops, or when the audio system keeps failing and needs to be opened again.</summary>
    private void RunEngine(MixerEngine engine, ref MixerSettings saved)
    {
        var followUp = new Stopwatch();
        var unsaved = new Stopwatch();
        var failures = 0;
        var sinceFullPass = new Stopwatch();
        var onlyDialMoved = false;
        while (failures < FailuresBeforeReopening)
        {
            try
            {
                var view = onlyDialMoved && sinceFullPass.Elapsed < IdleInterval ? engine.FollowDial() : null;
                if (view is null)
                {
                    sinceFullPass.Restart();
                    view = engine.Reconcile();
                }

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
            var wait = engine.IsGliding ? GlideInterval : following ? FollowUpInterval : unsaved.IsRunning ? SaveDelay : IdleInterval;
            onlyDialMoved = engine.IsGliding && !following;
            if (_work.TryTake(out var action, wait))
            {
                onlyDialMoved = !following;
                do
                {
                    if (action is null)
                    {
                        Interlocked.Exchange(ref _wakePending, 0);
                    }
                    else
                    {
                        try
                        {
                            action(engine);
                        }
                        catch (Exception exception) when (exception is not OutOfMemoryException)
                        {
                            Failed?.Invoke(exception);
                        }

                        onlyDialMoved = false;
                    }
                }
                while (_work.TryTake(out action));

                if (Interlocked.Exchange(ref _audioChanged, 0) == 1)
                {
                    onlyDialMoved = false;
                }
            }

            if (_work.IsCompleted)
            {
                break;
            }

            if (!ReferenceEquals(engine.Settings, saved) && unsaved.Elapsed >= SaveDelay)
            {
                if (Save(engine.Settings, attempts: 1))
                {
                    saved = engine.Settings;
                    unsaved.Reset();
                }
                else
                {
                    unsaved.Restart();
                }
            }
        }
    }

    /// <summary>
    /// Waits for a file that can't be read, such as one a backup program has open. Starting without it would replace
    /// the user's choices.
    /// </summary>
    /// <returns>Null when the host stops first.</returns>
    private MixerSettings? Load()
    {
        do
        {
            try
            {
                return _store.Load();
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                Failed?.Invoke(exception);
                Thread.Sleep(RetryInterval);
            }
        }
        while (!_work.IsAddingCompleted);

        return null;
    }

    private bool Save(MixerSettings settings, int attempts)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                _store.Save(settings);
                return true;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                Failed?.Invoke(exception);
                if (attempt >= attempts)
                {
                    return false;
                }

                Thread.Sleep(RetryInterval);
            }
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
