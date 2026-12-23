using PewPewBoomBoom.Core.Updates;

namespace PewPewBoomBoom.Tests;

public class UpdateFlowTests
{
    private readonly FakeUpdater _updater = new();
    private readonly List<Exception> _failures = [];
    private readonly List<UpdateStatus> _seen = [];
    private readonly UpdateFlow _flow;

    public UpdateFlowTests()
    {
        _flow = new UpdateFlow(_updater, _failures.Add);
        _flow.Changed += _seen.Add;
    }

    [Fact]
    public async Task Offers_nothing_when_up_to_date()
    {
        await _flow.CheckAsync(default);
        Assert.Empty(_seen);
        Assert.False(await _flow.InstallAsync(default));
        Assert.Equal(0, _updater.Downloads);
    }

    [Fact]
    public async Task Finding_an_update_only_offers_it()
    {
        _updater.HasUpdate = true;
        await _flow.CheckAsync(default);
        await _flow.CheckAsync(default);
        Assert.Equal([new UpdateStatus(UpdateStage.Available)], _seen);
        Assert.Equal((0, 0), (_updater.Downloads, _updater.Installs));
    }

    [Fact]
    public async Task Installing_downloads_first()
    {
        _updater.HasUpdate = true;
        await _flow.CheckAsync(default);
        Assert.True(await _flow.InstallAsync(default));
        Assert.Equal((1, 1), (_updater.Downloads, _updater.Installs));
        Assert.Equal(new UpdateStatus(UpdateStage.Downloading, 50), _seen[^1]);
        Assert.False(await _flow.InstallAsync(default));
    }

    [Fact]
    public async Task A_failed_download_installs_nothing_and_can_be_tried_again()
    {
        _updater.HasUpdate = true;
        await _flow.CheckAsync(default);
        _updater.Problem = new UntrustedReleaseException("bad");
        Assert.False(await _flow.InstallAsync(default));
        Assert.Equal(UpdateStage.Failed, _flow.Status.Stage);
        Assert.Equal(0, _updater.Installs);
        Assert.Same(_updater.Problem, Assert.Single(_failures));

        _updater.Problem = null;
        Assert.True(await _flow.InstallAsync(default));
        Assert.Equal(1, _updater.Installs);
    }

    [Fact]
    public async Task A_failed_check_is_reported_and_keeps_the_offer()
    {
        _updater.HasUpdate = true;
        await _flow.CheckAsync(default);
        _updater.Problem = new HttpRequestException("offline");
        await _flow.CheckAsync(default);
        Assert.Single(_failures);
        Assert.Equal(UpdateStage.Available, _flow.Status.Stage);
    }

    [Fact]
    public async Task Checks_at_once_and_after_every_interval_until_closed()
    {
        using var closing = new CancellationTokenSource();
        var waits = new List<TimeSpan>();
        await _flow.RunAsync((interval, cancel) =>
        {
            waits.Add(interval);
            if (waits.Count == 3)
            {
                closing.Cancel();
            }

            return Task.Delay(0, cancel);
        }, closing.Token);
        Assert.Equal(3, _updater.Checks);
        Assert.All(waits, w => Assert.Equal(UpdateFlow.CheckInterval, w));
    }

    private sealed class FakeUpdater : IUpdater
    {
        public bool HasUpdate { get; set; }

        public Exception? Problem { get; set; }

        public int Checks { get; private set; }

        public int Downloads { get; private set; }

        public int Installs { get; private set; }

        public Task<bool> CheckAsync(CancellationToken cancel)
        {
            Checks++;
            return Problem is null ? Task.FromResult(HasUpdate) : Task.FromException<bool>(Problem);
        }

        public Task DownloadAsync(Action<int> progress, CancellationToken cancel)
        {
            Downloads++;
            progress(50);
            return Problem is null ? Task.CompletedTask : Task.FromException(Problem);
        }

        public void InstallAfterExit() => Installs++;
    }
}
