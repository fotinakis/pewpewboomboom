using PewPewBoomBoom.Core;

namespace PewPewBoomBoom.Tests;

public class CorrectionLimiterTests
{
    [Fact]
    public void Pauses_after_a_burst_then_tries_again()
    {
        var time = new ManualTime();
        var limiter = new CorrectionLimiter(time, burst: 2, windowSeconds: 10);
        Assert.True(limiter.TryCorrect("a"));
        Assert.True(limiter.TryCorrect("a"));
        Assert.False(limiter.TryCorrect("a"));
        Assert.True(limiter.TryCorrect("b"));
        time.Advance(11);
        Assert.True(limiter.TryCorrect("a"));
    }

    [Fact]
    public void A_corrected_clock_does_not_make_the_pause_longer()
    {
        var time = new ManualTime();
        var limiter = new CorrectionLimiter(time, burst: 1, windowSeconds: 10);
        Assert.True(limiter.TryCorrect("a"));
        time.SetClock(-3600);
        time.Advance(11);
        Assert.True(limiter.TryCorrect("a"));
    }

    [Fact]
    public void A_user_action_clears_the_pause()
    {
        var limiter = new CorrectionLimiter(new ManualTime(), burst: 1);
        limiter.TryCorrect("a");
        limiter.Reset();
        Assert.True(limiter.TryCorrect("a"));
    }
}

public class StuckAppDetectorTests
{
    private static readonly MixerSettings Settings = SettingsEditor.PinApp(new MixerSettings(), "g.exe", "G", ChannelId.Game);
    private readonly ManualTime _time = new();
    private readonly StuckAppDetector _detector;

    public StuckAppDetectorTests() => _detector = new StuckAppDetector(_time);

    private IReadOnlySet<string> Update(string device, bool playing = true, string key = "g.exe") =>
        _detector.Update(AppSessions.ByApp([Build.Session(1, key, device, playing)]), Settings, Build.Targets(master: "h", game: "h"));

    [Fact]
    public void Reports_an_app_that_stays_on_the_wrong_device()
    {
        Assert.Empty(Update("s"));
        _time.Advance(4);
        Assert.Empty(Update("s"));
        _time.Advance(1);
        Assert.Equal(["g.exe"], Update("s"));
        Assert.Empty(Update("h"));
        Assert.Empty(Update("s"));
    }

    [Fact]
    public void A_corrected_clock_does_not_look_like_waiting()
    {
        Update("s");
        _time.SetClock(3600);
        Assert.Empty(Update("s"));
    }

    [Fact]
    public void Ignores_quiet_and_unpinned_apps()
    {
        Update("s", playing: false);
        Update("s", key: "a.exe");
        _time.Advance(60);
        Assert.Empty(Update("s", playing: false));
        Assert.Empty(Update("s", key: "a.exe"));
    }
}
