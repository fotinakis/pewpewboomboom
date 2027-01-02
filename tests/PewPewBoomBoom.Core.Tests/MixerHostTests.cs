using System.Collections.Concurrent;
using PewPewBoomBoom.Core;

namespace PewPewBoomBoom.Tests;

public sealed class MixerHostTests : IDisposable
{
    private readonly FakeAudioSystem _audio = new();
    private readonly FakeExtras _extras = new();
    private readonly MemoryStore _store = new();
    private readonly BlockingCollection<MixerView> _views = [];
    private readonly BlockingCollection<Exception> _errors = [];
    private readonly MixerHost _host;

    public MixerHostTests()
    {
        _audio.AddDevice("a");
        _host = new MixerHost(() => _audio, _store, [_extras]);
        _host.ViewChanged += _views.Add;
        _host.Failed += _errors.Add;
    }

    private MixerView Next()
    {
        Assert.True(_views.TryTake(out var view, TimeSpan.FromSeconds(5)));
        return view;
    }

    [Fact]
    public void User_actions_show_at_once_and_are_saved_on_exit()
    {
        _host.Start();
        Next();
        Assert.True(_extras.IsStarted);
        _host.Post(e => e.Edit(s => SettingsEditor.SetVolume(s, ChannelId.Game, 0.25)));
        Assert.Equal(0.25, Next().Channels.Single(c => c.Id == ChannelId.Game).Volume);
        _host.Dispose();
        Assert.Equal(0.25, _store.Saved![ChannelId.Game].Volume);
        Assert.True(_audio.IsDisposed);
    }

    [Fact]
    public void Windows_and_add_on_changes_wake_it()
    {
        _host.Start();
        Next();
        _host.Post(_ => _audio.AddDevice("b"));
        Assert.Equal(2, Next().Channels[0].Devices.Count);
        _host.Post(_ => _audio.AddDevice("c"));
        _audio.RaiseChanged();
        Assert.Equal(3, Next().Channels[0].Devices.Count);
        _extras.Set(new DeviceExtraState(Guid.NewGuid(), true, BalanceDial.Centered));
        Assert.NotNull(Next().Balance);
    }

    [Fact]
    public void Windows_changes_are_seen_while_the_dial_turns()
    {
        var headset = Guid.NewGuid();
        _extras.Set(new DeviceExtraState(headset, true, new BalanceDial(1, 1)));
        _host.Start();
        Next();
        _host.Post(_ =>
        {
            _audio.AddDevice("b");
            _audio.RaiseChanged();
            _extras.Set(new DeviceExtraState(headset, true, new BalanceDial(1, 0.5)));
        });
        var view = Next();
        Assert.Equal(2, view.Channels[0].Devices.Count);
        Assert.Equal(0.25, view.Balance!.Position);
    }

    [Fact]
    public void One_dial_reading_glides_to_its_end_without_more_wakes()
    {
        var headset = Guid.NewGuid();
        _audio.AddApp(1, "discord.exe");
        _extras.Set(new DeviceExtraState(headset, true, new BalanceDial(1, 1)));
        _host.Start();
        Next();
        _host.Post(_ => _audio.Log.Clear());
        _extras.Set(new DeviceExtraState(headset, true, new BalanceDial(1, 0)));
        Assert.Equal(0, Next().Balance!.Position);
        Thread.Sleep(500);
        _host.Dispose();
        Assert.Equal(0, _audio.App("discord.exe").Volume);
        Assert.InRange(_audio.Log.Count(l => l.StartsWith("session", StringComparison.Ordinal)), 3, 15);
    }

    [Fact]
    public void A_dial_that_keeps_turning_does_not_hold_up_the_slow_check()
    {
        var headset = Guid.NewGuid();
        _extras.Set(new DeviceExtraState(headset, true, new BalanceDial(1, 1)));
        _host.Start();
        Next();
        _host.Post(_ => _audio.AddDevice("b"));
        Next();
        _audio.AddDevice("c");
        var seen = SpinWait.SpinUntil(
            () =>
            {
                _extras.Set(new DeviceExtraState(headset, true, new BalanceDial(1, Random.Shared.NextDouble())));
                Thread.Sleep(10);
                return _views.TryTake(out var view) && view.Channels[0].Devices.Count == 3;
            },
            TimeSpan.FromSeconds(8));
        Assert.True(seen);
    }

    [Fact]
    public void Keeps_running_after_an_error()
    {
        _audio.CaptureError = new InvalidOperationException("gone");
        _host.Start();
        Assert.True(_errors.TryTake(out _, TimeSpan.FromSeconds(5)));
        _host.Post(_ => _audio.CaptureError = null);
        Next();
    }

    [Fact]
    public void A_throwing_action_is_reported_without_reopening_audio()
    {
        var opened = 0;
        using var host = new MixerHost(() =>
        {
            opened++;
            return _audio;
        }, _store, []);
        host.ViewChanged += _views.Add;
        host.Failed += _errors.Add;
        host.Start();
        Next();
        host.Post(_ => throw new InvalidOperationException("bad action"));
        Assert.True(_errors.TryTake(out _, TimeSpan.FromSeconds(5)));
        host.Post(_ => _audio.AddDevice("b"));
        Assert.Equal(2, Next().Channels[0].Devices.Count);
        Assert.Equal(1, opened);
    }

    [Fact]
    public void Opens_audio_again_when_it_is_missing_or_keeps_failing()
    {
        var opened = 0;
        var broken = new FakeAudioSystem { CaptureError = new InvalidOperationException("service stopped") };
        using var host = new MixerHost(() => ++opened switch { 1 => throw new InvalidOperationException("not ready"), 2 => broken, _ => _audio }, _store, []);
        host.ViewChanged += _views.Add;
        host.Failed += _errors.Add;
        host.Post(e => e.Edit(s => SettingsEditor.SetVolume(s, ChannelId.Game, 0.25)));
        host.Post(_ => { });
        host.Start();
        for (var i = 0; i < 4; i++)
        {
            Assert.True(_errors.TryTake(out _, TimeSpan.FromSeconds(5)));
            broken.RaiseChanged();
        }

        Assert.Equal(0.25, Next().Channels.Single(c => c.Id == ChannelId.Game).Volume);
        Assert.True(broken.IsDisposed);
    }

    [Fact]
    public void Waits_for_a_settings_file_that_is_locked()
    {
        _store.Failures = 2;
        _host.Start();
        Next();
        Assert.Equal(2, _errors.Count);
    }

    [Fact]
    public void Saves_again_after_a_failed_save()
    {
        _host.Start();
        Next();
        _host.Post(e =>
        {
            _store.Failures = 1;
            e.Edit(s => SettingsEditor.SetVolume(s, ChannelId.Game, 0.25));
        });
        Assert.True(_errors.TryTake(out _, TimeSpan.FromSeconds(5)));
        Assert.True(SpinWait.SpinUntil(() => _store.Saved?[ChannelId.Game].Volume == 0.25, TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public void Saves_on_exit_even_if_the_first_try_fails()
    {
        _host.Start();
        Next();
        _host.Post(e =>
        {
            _store.Failures = 2;
            e.Edit(s => SettingsEditor.SetVolume(s, ChannelId.Game, 0.25));
        });
        _host.Dispose();
        Assert.Equal(0.25, _store.Saved![ChannelId.Game].Volume);
    }

    [Fact]
    public void Saves_on_exit_even_if_audio_is_gone()
    {
        var opened = 0;
        using var host = new MixerHost(() => ++opened == 1 ? _audio : throw new InvalidOperationException("not coming back"), _store, []);
        host.ViewChanged += _views.Add;
        host.Failed += _errors.Add;
        host.Start();
        Next();
        host.Post(e =>
        {
            _audio.CaptureError = new InvalidOperationException("service stopped");
            e.Edit(s => SettingsEditor.SetVolume(s, ChannelId.Game, 0.25));
        });
        for (var i = 0; i < 4; i++)
        {
            Assert.True(_errors.TryTake(out _, TimeSpan.FromSeconds(5)));
            _audio.RaiseChanged();
        }

        host.Dispose();
        Assert.Equal(0.25, _store.Saved![ChannelId.Game].Volume);
    }

    [Fact]
    public void Sound_waits_for_the_first_answer_about_a_headset()
    {
        var headset = Guid.NewGuid();
        var ready = new TaskCompletionSource();
        var extras = new FakeExtras { Ready = ready.Task };
        _audio.AddDevice("headphones", kind: DeviceKind.Headphones, container: headset);
        using var host = new MixerHost(() => _audio, _store, [extras]);
        host.ViewChanged += _views.Add;
        host.Start();
        Assert.False(_views.TryTake(out _, 200));
        extras.Set(new DeviceExtraState(headset, false, null));
        ready.SetResult();
        Next();
        Assert.DoesNotContain("default headphones", _audio.Log);
    }

    [Fact]
    public void A_silent_add_on_does_not_stop_the_mixer()
    {
        using var host = new MixerHost(() => _audio, _store, [new FakeExtras { Ready = new TaskCompletionSource().Task }]);
        host.ViewChanged += _views.Add;
        host.Start();
        Next();
    }

    [Fact]
    public void Ignores_actions_after_it_stops()
    {
        _host.Start();
        _host.Dispose();
        _host.Post(_ => Assert.Fail("Must not run."));
        _host.Dispose();
    }

    public void Dispose() => _host.Dispose();
}
