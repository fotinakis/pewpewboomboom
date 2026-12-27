using PewPewBoomBoom.Core;

namespace PewPewBoomBoom.Tests;

public sealed class BackgroundExtrasTests : IDisposable
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(8);
    private static readonly DeviceExtraState Headset = new(Guid.NewGuid(), true, null, 80);

    private readonly FakeAddOn _addOn = new();
    private readonly SemaphoreSlim _changed = new(0);

    public BackgroundExtrasTests() => _addOn.Changed += () => _changed.Release();

    public void Dispose()
    {
        _addOn.Dispose();
        _changed.Dispose();
    }

    [Fact]
    public async Task Announces_only_what_is_new()
    {
        _addOn.Found = [Headset];
        _addOn.Start();
        Assert.True(await _changed.WaitAsync(Patience));
        Assert.Equal([Headset], _addOn.States);
        await _addOn.LookAgainAsync();
        Assert.Equal(0, _changed.CurrentCount);

        _addOn.Found = [];
        Assert.True(await _changed.WaitAsync(Patience));
        Assert.Empty(_addOn.States);
    }

    [Fact]
    public async Task A_failed_look_keeps_the_last_state_and_does_not_stop_it()
    {
        _addOn.Found = [Headset];
        _addOn.Start();
        Assert.True(await _changed.WaitAsync(Patience));
        _addOn.Found = null;
        await _addOn.LookAgainAsync();
        Assert.Equal([Headset], _addOn.States);
        _addOn.Found = [];
        Assert.True(await _changed.WaitAsync(Patience));
    }

    [Fact]
    public async Task Is_ready_even_when_the_first_look_fails()
    {
        Assert.False(_addOn.Ready.IsCompleted);
        _addOn.Start();
        await _addOn.Ready.WaitAsync(Patience);
        Assert.Empty(_addOn.States);
    }

    [Fact]
    public async Task Stops_looking_when_disposed()
    {
        _addOn.Start();
        await _addOn.LookAgainAsync();
        _addOn.Dispose();
        var looks = _addOn.Looks;
        await Task.Delay(50);
        Assert.Equal(looks, _addOn.Looks);
        _addOn.Dispose();
    }

    /// <summary>Finds what a test tells it to, and fails for null.</summary>
    private sealed class FakeAddOn() : BackgroundExtras(TimeSpan.FromMilliseconds(5))
    {
        private int _looks;

        public volatile IReadOnlyList<DeviceExtraState>? Found;

        public int Looks => Volatile.Read(ref _looks);

        /// <summary>The second new look starts after the first one was handled.</summary>
        public async Task LookAgainAsync()
        {
            var wanted = Looks + 2;
            using var timeout = new CancellationTokenSource(Patience);
            while (Looks < wanted)
            {
                await Task.Delay(1, timeout.Token);
            }
        }

        protected override Task LookAsync(CancellationToken cancel)
        {
            Interlocked.Increment(ref _looks);
            Publish(Found ?? throw new InvalidOperationException("Nothing to see."));
            return Task.CompletedTask;
        }
    }
}
