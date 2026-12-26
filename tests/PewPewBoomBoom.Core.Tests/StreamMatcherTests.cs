using PewPewBoomBoom.Core;
using PewPewBoomBoom.Core.Eq;

namespace PewPewBoomBoom.Tests;

public class StreamMatcherTests
{
    private readonly StreamMatcher _matcher = new();
    private readonly StreamState[] _streams = [new(false, 0, 0, new float[8]), new(false, 0, 0, new float[8]), new(false, 0, 0, new float[8])];
    private long _now = 1000;

    private void Open(int place) => _streams[place] = new StreamState(true, _streams[place].Turn + 1, 0, new float[8]);

    private void Play(int place, float level)
    {
        var stream = _streams[place];
        stream.Peaks[stream.Blocks % 8] = level;
        _streams[place] = stream with { Blocks = stream.Blocks + 1 };
    }

    private bool Look(params (int, float)[] levels)
    {
        _now += 10;
        var isSearching = _matcher.Look(_streams, _now);
        _matcher.Compare(_streams, levels);
        return isSearching;
    }

    [Fact]
    public void Levels_tell_apps_apart()
    {
        Open(0);
        Open(1);
        for (var block = 1; block < 10; block++)
        {
            Play(0, 0.1f + (block * 0.01f));
            Play(1, 0.5f + (block * 0.01f));
            Assert.Equal(block <= 2, Look((200, 0.1f + (block * 0.01f)), (100, 0.5f + (block * 0.01f))));
        }

        Assert.Equal([200, 100, null], _matcher.Processes);
    }

    [Fact]
    public void One_level_is_not_enough_unless_it_stays_for_long()
    {
        Open(0);
        for (var i = 0; i < 50; i++)
        {
            Play(0, 0.5f);
            Look((100, 0.5f));
        }

        Assert.Null(_matcher.Processes[0]);
        for (var i = 0; i < 50; i++)
        {
            Play(0, 0.5f);
            Look((100, 0.5f));
        }

        Assert.Equal(100, _matcher.Processes[0]);
    }

    [Fact]
    public void Equal_levels_prove_nothing()
    {
        Open(0);
        Open(1);
        for (var block = 1; block < 200; block++)
        {
            Play(0, block * 0.001f);
            Play(1, block * 0.001f);
            Assert.True(Look((100, block * 0.001f), (200, block * 0.001f)));
        }

        Assert.Equal([null, null, null], _matcher.Processes);
    }

    [Fact]
    public void Two_apps_that_fit_as_well_prove_nothing()
    {
        Open(0);
        for (var block = 1; block < 50; block++)
        {
            Play(0, block * 0.01f);
            Look((100, block * 0.01f), (200, block * 0.01f));
        }

        Assert.Null(_matcher.Processes[0]);
    }

    [Fact]
    public void A_place_that_changes_hands_starts_over()
    {
        Levels_tell_apps_apart();
        Open(0);
        Play(0, 0.3f);
        Assert.True(Look());
        Assert.Equal([null, 100, null], _matcher.Processes);
    }

    [Fact]
    public void A_pause_keeps_the_app()
    {
        Levels_tell_apps_apart();
        _now += 10_000;
        Assert.False(Look());
        Play(0, 0.3f);
        Assert.False(Look());
        Assert.Equal(200, _matcher.Processes[0]);
    }

    [Fact]
    public void Silent_and_closed_streams_need_no_app()
    {
        Assert.False(Look());
        Open(0);
        Play(0, 0.1f);
        Assert.True(Look());
        _now += 1000;
        Assert.False(Look());
        Play(0, 0.1f);
        _streams[0] = _streams[0] with { IsOpen = false };
        Assert.False(Look());
    }

    [Fact]
    public void An_unknown_stream_gets_the_only_channel_left()
    {
        Levels_tell_apps_apart();
        EqApp game = new(100, "s", ChannelId.Game), chat = new(200, "s", ChannelId.Chat), music = new(300, "s", ChannelId.Aux), more = new(301, "s", ChannelId.Aux);
        Assert.Null(_matcher.Fallback([game, chat]));
        Assert.Equal(ChannelId.Aux, _matcher.Fallback([game, chat, music, more]));
        Assert.Null(_matcher.Fallback([game, chat, music, new(400, "s", ChannelId.Master)]));
    }
}
