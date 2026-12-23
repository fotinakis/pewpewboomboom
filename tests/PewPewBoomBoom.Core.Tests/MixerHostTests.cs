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
    public void Keeps_running_after_an_error()
    {
        _audio.CaptureError = new InvalidOperationException("gone");
        _host.Start();
        Assert.True(_errors.TryTake(out _, TimeSpan.FromSeconds(5)));
        _host.Post(_ => _audio.CaptureError = null);
        Next();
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
    public void Ignores_actions_after_it_stops()
    {
        _host.Start();
        _host.Dispose();
        _host.Post(_ => Assert.Fail("Must not run."));
        _host.Dispose();
    }

    public void Dispose() => _host.Dispose();
}
