namespace PewPewBoomBoom.App.Tests;

public class AppCoordinatorTests
{
    [Theory]
    [InlineData(false, null, false, true)]
    [InlineData(false, "sig", true, true)]
    [InlineData(true, "sig", false, true)]
    [InlineData(true, "sig", true, false)]
    [InlineData(true, null, false, false)]
    public async Task Exits_on_unhandled_error_only_when_unseen_or_unconfirmed(bool hasTray, string? signal, bool confirmFirst, bool shouldExit)
    {
        using var coordinator = new AppCoordinator();
        if (confirmFirst)
        {
            await coordinator.ProveStartAsync(new LaunchOptions("", WindowStart.Open), isInstalled: false, _ => { }, () => { }, _ => { });
        }

        Assert.Equal(shouldExit, coordinator.ShouldExitOnUnhandledError(hasTray, signal));
    }

    [Fact]
    public async Task Prove_start_confirms_then_drops_previous_unless_broken()
    {
        var confirmed = "";
        var dropped = 0;
        using var coordinator = new AppCoordinator();
        await coordinator.ProveStartAsync(
            new LaunchOptions("", WindowStart.Open, StartedSignal: "sig"),
            isInstalled: true,
            signal => confirmed = signal,
            () => dropped++,
            _ => { },
            proofTime: TimeSpan.Zero,
            delay: (_, _) => Task.CompletedTask);
        Assert.Equal("sig", confirmed);
        Assert.True(coordinator.IsConfirmed);
        Assert.Equal(1, dropped);

        coordinator.MarkBroken();
        await coordinator.ProveStartAsync(
            new LaunchOptions("", WindowStart.Open),
            isInstalled: true,
            _ => { },
            () => dropped++,
            _ => { },
            proofTime: TimeSpan.Zero,
            delay: (_, _) => Task.CompletedTask);
        Assert.Equal(1, dropped);
    }

    [Fact]
    public async Task Prove_start_logs_errors_and_ignores_cancellation()
    {
        var errors = new List<Exception>();
        using var coordinator = new AppCoordinator();
        await coordinator.ProveStartAsync(
            new LaunchOptions("", WindowStart.Open),
            isInstalled: true,
            _ => { },
            () => throw new InvalidOperationException("boom"),
            errors.Add,
            proofTime: TimeSpan.Zero,
            delay: (_, _) => Task.CompletedTask);
        Assert.Single(errors);

        errors.Clear();
        await coordinator.ProveStartAsync(
            new LaunchOptions("", WindowStart.Open),
            isInstalled: true,
            _ => { },
            () => { },
            errors.Add,
            delay: (_, token) =>
            {
                coordinator.Dispose();
                return Task.Delay(Timeout.Infinite, token);
            });
        Assert.Empty(errors);
    }

    [Fact]
    public async Task Run_update_action_requests_shutdown_only_on_true_and_logs_failures()
    {
        var shutdowns = 0;
        var errors = new List<Exception>();
        using var coordinator = new AppCoordinator();

        await coordinator.RunUpdateActionAsync(_ => Task.FromResult(false), () => shutdowns++, errors.Add);
        Assert.Equal(0, shutdowns);

        await coordinator.RunUpdateActionAsync(_ => Task.FromResult(true), () => shutdowns++, errors.Add);
        Assert.Equal(1, shutdowns);

        await coordinator.RunUpdateActionAsync(_ => Task.FromException<bool>(new InvalidOperationException("nope")), () => shutdowns++, errors.Add);
        Assert.Single(errors);
        Assert.Equal(1, shutdowns);

        await coordinator.RunUpdateActionAsync(token =>
        {
            coordinator.Dispose();
            return Task.FromCanceled<bool>(token);
        }, () => shutdowns++, errors.Add);
        Assert.Single(errors);
        Assert.Equal(1, shutdowns);
    }

    [Fact]
    public void Disposes_owned_resources_in_reverse_order_once()
    {
        var order = new List<string>();
        var coordinator = new AppCoordinator();
        coordinator.Own(new Tracker("first", order));
        coordinator.Own(new Tracker("second", order));
        coordinator.Dispose();
        coordinator.Dispose();
        Assert.Equal(["second", "first"], order);
        Assert.True(coordinator.Closing.IsCancellationRequested);
    }

    private sealed class Tracker(string name, List<string> order) : IDisposable
    {
        public void Dispose() => order.Add(name);
    }
}
