using PewPewBoomBoom.Core;
using PewPewBoomBoom.Windows;

namespace PewPewBoomBoom.Windows.Tests;

public class EqStreamMatcherTests
{
    private const ulong HeadsetHash = 0x1111UL;
    private const ulong SpeakersHash = 0x2222UL;

    [Fact]
    public void Single_channel_on_endpoint_assigns_immediately()
    {
        var matcher = new EqStreamMatcher();
        var stream = MakeStream(slot: 0, id: 1, HeadsetHash, tick: 100, new float[16], lastMs: 5000);
        var sessions = new[]
        {
            new SessionMeterSample("h", HeadsetHash, "overwatch.exe", ChannelId.Game, 0.2f, IsPlaying: true),
        };
        var appChannels = new Dictionary<string, ChannelId>(StringComparer.OrdinalIgnoreCase)
        {
            ["overwatch.exe"] = ChannelId.Game,
        };

        var result = matcher.Match([stream], sessions, appChannels, nowMs: 5000);
        Assert.Equal(ChannelId.Game, result[0]);
    }

    [Fact]
    public void Correlates_simultaneous_game_and_chat_even_under_eq_attenuation_and_follows_channel_move()
    {
        var matcher = new EqStreamMatcher();
        var gameHistory = new float[16];
        var chatHistory = new float[16];
        var gameStreamHist = new float[16];
        var chatStreamHist = new float[16];

        var appChannels = new Dictionary<string, ChannelId>(StringComparer.OrdinalIgnoreCase)
        {
            ["overwatch.exe"] = ChannelId.Game,
            ["discord.exe"] = ChannelId.Chat,
        };

        float[] gamePattern = [0.8f, 0.1f, 0.9f, 0.0f, 0.7f, 0.2f, 0.85f, 0.0f];
        float[] chatPattern = [0.0f, 0.6f, 0.0f, 0.75f, 0.0f, 0.5f, 0.0f, 0.65f];

        Dictionary<int, ChannelId?> last = [];
        for (var i = 0; i < gamePattern.Length; i++)
        {
            var tick = (uint)(100 + i);
            var nowMs = (ulong)tick * EqStreamMatcher.BucketMs;
            gameHistory[tick % 16] = gamePattern[i];
            chatHistory[tick % 16] = chatPattern[i];
            // Game stream attenuated by 0.5x EQ preamp
            gameStreamHist[tick % 16] = gamePattern[i] * 0.5f;
            chatStreamHist[tick % 16] = chatPattern[i];

            var streams = new[]
            {
                MakeStream(0, 1, HeadsetHash, tick, gameStreamHist, nowMs),
                MakeStream(1, 2, HeadsetHash, tick, chatStreamHist, nowMs),
            };
            // Discord with two processes aggregated by AppKey
            var sessions = new[]
            {
                new SessionMeterSample("h", HeadsetHash, "overwatch.exe", ChannelId.Game, gamePattern[i], IsPlaying: true),
                new SessionMeterSample("h", HeadsetHash, "discord.exe", ChannelId.Chat, chatPattern[i] * 0.2f, IsPlaying: true),
                new SessionMeterSample("h", HeadsetHash, "discord.exe", ChannelId.Chat, chatPattern[i], IsPlaying: true),
            };

            last = matcher.Match(streams, sessions, appChannels, nowMs);
        }

        Assert.Equal(ChannelId.Game, last[0]);
        Assert.Equal(ChannelId.Chat, last[1]);

        // Moving Discord to Aux updates its locked match immediately.
        appChannels["discord.exe"] = ChannelId.Aux;
        var moveTick = 108u;
        var moveMs = (ulong)moveTick * EqStreamMatcher.BucketMs;
        gameStreamHist[moveTick % 16] = 0.4f;
        chatStreamHist[moveTick % 16] = 0.3f;
        var moved = matcher.Match(
            [
                MakeStream(0, 1, HeadsetHash, moveTick, gameStreamHist, moveMs),
                MakeStream(1, 2, HeadsetHash, moveTick, chatStreamHist, moveMs),
            ],
            [
                new SessionMeterSample("h", HeadsetHash, "overwatch.exe", ChannelId.Game, 0.8f, IsPlaying: true),
                new SessionMeterSample("h", HeadsetHash, "discord.exe", ChannelId.Aux, 0.3f, IsPlaying: true),
            ],
            appChannels,
            moveMs);

        Assert.Equal(ChannelId.Game, moved[0]);
        Assert.Equal(ChannelId.Aux, moved[1]);
    }

    [Fact]
    public void Isolates_endpoints_and_prunes_stale_streams()
    {
        var matcher = new EqStreamMatcher();
        var fresh = MakeStream(0, 1, HeadsetHash, tick: 200, new float[16], lastMs: 10000);
        var stale = MakeStream(1, 2, SpeakersHash, tick: 50, new float[16], lastMs: 2000);
        var sessions = new[]
        {
            new SessionMeterSample("s", SpeakersHash, "spotify.exe", ChannelId.Aux, 0.5f, IsPlaying: true),
        };
        var appChannels = new Dictionary<string, ChannelId>(StringComparer.OrdinalIgnoreCase)
        {
            ["spotify.exe"] = ChannelId.Aux,
        };

        var result = matcher.Match([fresh, stale], sessions, appChannels, nowMs: 10000);
        Assert.Null(result[0]); // Speakers session does not cross-match onto Headset stream
        Assert.False(result.ContainsKey(1)); // Stale stream pruned
    }

    private static EqStreamTelemetry MakeStream(int slot, uint id, ulong hash, uint tick, float[] history, ulong lastMs) =>
        new(slot, id, lastMs, hash, 48000, 2, null, 0f, 0f, tick, (float[])history.Clone());
}
