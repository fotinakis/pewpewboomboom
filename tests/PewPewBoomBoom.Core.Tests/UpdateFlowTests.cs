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
        Assert.Equal([new(UpdateStage.Available), new(UpdateStage.Downloading), new(UpdateStage.Downloading, 50)], _seen);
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
        _updater.CheckProblem = new HttpRequestException("offline");
        await _flow.CheckAsync(default);
        Assert.Single(_failures);
        Assert.Equal(UpdateStage.Available, _flow.Status.Stage);
    }

    [Fact]
    public async Task Checks_at_once_and_after_every_interval_until_closed()
    {
        using var closing = new CancellationTokenSource();
        var waits = new List<TimeSpan>();
        var shouldClose = await _flow.RunAsync((interval, cancel) =>
        {
            waits.Add(interval);
            if (waits.Count == 3)
            {
                closing.Cancel();
            }

            return Task.Delay(0, cancel);
        }, closing.Token);
        Assert.False(shouldClose);
        Assert.Equal(3, _updater.Checks);
        Assert.All(waits, w => Assert.Equal(UpdateFlow.CheckInterval, w));
    }

    [Fact]
    public async Task Automatically_installs_when_a_scheduled_check_finds_an_update()
    {
        _updater.HasUpdate = true;
        var shouldClose = await _flow.RunAsync((_, _) => throw new InvalidOperationException("must not wait"), default);
        Assert.True(shouldClose);
        Assert.Equal((1, 1, 1), (_updater.Checks, _updater.Downloads, _updater.Installs));
        Assert.Equal([new(UpdateStage.Downloading), new(UpdateStage.Downloading, 50)], _seen);
    }

    [Fact]
    public async Task Automatically_installs_on_a_later_scheduled_check()
    {
        var waits = new List<TimeSpan>();
        var shouldClose = await _flow.RunAsync((interval, _) =>
        {
            waits.Add(interval);
            _updater.HasUpdate = true;
            return Task.CompletedTask;
        }, default);
        Assert.True(shouldClose);
        Assert.Equal([UpdateFlow.CheckInterval], waits);
        Assert.Equal((2, 1, 1), (_updater.Checks, _updater.Downloads, _updater.Installs));
    }

    [Fact]
    public async Task Retries_automatically_on_the_next_interval_after_a_failed_auto_update()
    {
        _updater.HasUpdate = true;
        _updater.Problem = new HttpRequestException("drop");
        var waits = 0;
        var shouldClose = await _flow.RunAsync((_, _) =>
        {
            waits++;
            Assert.Equal(UpdateStage.Failed, _flow.Status.Stage);
            _updater.Problem = null;
            return Task.CompletedTask;
        }, default);
        Assert.True(shouldClose);
        Assert.Equal(1, waits);
        Assert.Equal(1, _updater.Installs);
    }

    [Fact]
    public async Task Waits_before_auto_retrying_when_coming_back_from_a_failed_update()
    {
        var flow = new UpdateFlow(_updater, _failures.Add, lastFailed: true);
        _updater.HasUpdate = true;
        var waits = new List<TimeSpan>();
        var shouldClose = await flow.RunAsync((interval, _) =>
        {
            waits.Add(interval);
            Assert.Equal((0, 0), (_updater.Downloads, _updater.Installs));
            Assert.Equal(UpdateStage.Failed, flow.Status.Stage);
            return Task.CompletedTask;
        }, default);
        Assert.True(shouldClose);
        Assert.Equal([UpdateFlow.CheckInterval], waits);
        Assert.Equal((1, 1), (_updater.Downloads, _updater.Installs));
    }

    [Fact]
    public async Task Does_not_install_when_a_failed_update_is_no_longer_offered()
    {
        var flow = new UpdateFlow(_updater, _failures.Add, lastFailed: true);
        using var closing = new CancellationTokenSource();
        var waits = 0;
        var shouldClose = await flow.RunAsync((_, cancel) =>
        {
            if (++waits == 2)
            {
                closing.Cancel();
            }

            return Task.Delay(0, cancel);
        }, closing.Token);
        Assert.False(shouldClose);
        Assert.Equal(UpdateStage.None, flow.Status.Stage);
        Assert.Equal((0, 0), (_updater.Downloads, _updater.Installs));
    }

    [Fact]
    public async Task A_new_version_that_cannot_start_leaves_the_app_open()
    {
        _updater.HasUpdate = true;
        await _flow.CheckAsync(default);
        _updater.HandOverProblem = new InvalidOperationException("no");
        Assert.False(await _flow.InstallAsync(default));
        Assert.Equal(UpdateStage.Failed, _flow.Status.Stage);
    }

    [Fact]
    public async Task A_check_on_request_answers_for_a_moment()
    {
        var shown = TimeSpan.Zero;
        await _flow.CheckNowAsync((time, _) =>
        {
            shown = time;
            Assert.Equal(UpdateStage.UpToDate, _flow.Status.Stage);
            return Task.CompletedTask;
        }, default);
        Assert.Equal(UpdateFlow.AnswerTime, shown);
        Assert.Equal([UpdateStage.Checking, UpdateStage.UpToDate, UpdateStage.None], _seen.Select(s => s.Stage));
    }

    [Fact]
    public async Task A_check_on_request_says_when_it_did_not_work()
    {
        _updater.CheckProblem = new HttpRequestException("offline");
        await _flow.CheckNowAsync((_, _) => Task.CompletedTask, default);
        Assert.Equal([UpdateStage.Checking, UpdateStage.CheckFailed, UpdateStage.None], _seen.Select(s => s.Stage));
    }

    [Fact]
    public async Task A_check_on_request_offers_what_it_finds()
    {
        _updater.HasUpdate = true;
        await _flow.CheckNowAsync((_, _) => throw new InvalidOperationException("nothing to wait for"), default);
        await _flow.CheckNowAsync((_, _) => throw new InvalidOperationException("already found"), default);
        Assert.Equal([UpdateStage.Checking, UpdateStage.Available], _seen.Select(s => s.Stage));
    }

    [Fact]
    public async Task Coming_back_from_a_failed_update_says_so_and_offers_it_again()
    {
        var flow = new UpdateFlow(_updater, _failures.Add, lastFailed: true);
        Assert.Equal(UpdateStage.Failed, flow.Status.Stage);
        _updater.HasUpdate = true;
        await flow.CheckAsync(default);
        Assert.Equal(UpdateStage.Failed, flow.Status.Stage);
        Assert.True(await flow.InstallAsync(default));
    }

    private sealed class FakeUpdater : IUpdater
    {
        public bool HasUpdate { get; set; }

        public Exception? CheckProblem { get; set; }

        public Exception? Problem { get; set; }

        public Exception? HandOverProblem { get; set; }

        public int Checks { get; private set; }

        public int Downloads { get; private set; }

        public int Installs { get; private set; }

        public Task<bool> CheckAsync(CancellationToken cancel)
        {
            Checks++;
            return CheckProblem is null ? Task.FromResult(HasUpdate) : Task.FromException<bool>(CheckProblem);
        }

        public Task DownloadAsync(Action<int> progress, CancellationToken cancel)
        {
            Downloads++;
            progress(50);
            progress(50);
            return Problem is null ? Task.CompletedTask : Task.FromException(Problem);
        }

        public Task HandOverAsync(CancellationToken cancel)
        {
            Installs++;
            return HandOverProblem is null ? Task.CompletedTask : Task.FromException(HandOverProblem);
        }
    }
}
