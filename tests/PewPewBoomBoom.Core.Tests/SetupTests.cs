using PewPewBoomBoom.Core.Updates;

namespace PewPewBoomBoom.Tests;

public class SetupCommandTests
{
    [Fact]
    public void Only_the_installed_program_is_the_app()
    {
        Assert.Equal(SetupJob.None, SetupCommand.Parse(["--background"], isInstalled: true).Job);
        Assert.Equal(["--background"], SetupCommand.Parse(["--background"], isInstalled: true).AppArguments);
        Assert.Equal(SetupJob.Install, SetupCommand.Parse(["--background"], isInstalled: false).Job);
        Assert.Equal(SetupJob.Uninstall, SetupCommand.Parse(["--uninstall"], isInstalled: true).Job);
        Assert.Equal(SetupJob.Install, SetupCommand.Parse(["--uninstall"], isInstalled: false).Job);
        Assert.Equal(SetupJob.None, SetupCommand.Parse(["--update", "1", "x"], isInstalled: true).Job);
        Assert.Equal(SetupJob.Install, SetupCommand.Parse(["--update", "x", "x"], isInstalled: false).Job);
    }

    [Fact]
    public void An_update_keeps_every_detail()
    {
        var command = SetupCommand.Parse([.. SetupCommand.ForUpdate(42, "signal", ["--settings", "a b"])], isInstalled: false);
        Assert.Equal((SetupJob.Update, 42, "signal"), (command.Job, command.OldProcess, command.ReadySignal));
        Assert.Equal(["--settings", "a b"], command.AppArguments);
    }
}

public class SetupRunnerTests
{
    private static readonly Version New = new(1, 1, 0);
    private static readonly string[] Arguments = ["--background"];

    private readonly FakeSetup _setup = new();
    private readonly List<Exception> _failures = [];

    private SetupRunner Runner => new(_setup, _setup, New, "--failed", _failures.Add);

    [Fact]
    public void Installs_for_the_first_time()
    {
        _setup.InstalledVersion = null;
        Assert.Equal(SetupResult.Done, Runner.Install(Arguments));
        Assert.Equal(["stage", "stop", "swap", "confirm --background", "drop", "register 1.1.0 True", "clean"], _setup.Steps);
        Assert.Empty(_failures);
    }

    [Fact]
    public void Updates_only_once_the_old_version_has_ended()
    {
        var result = Runner.Update(() =>
        {
            _setup.Steps.Add("wait");
            return true;
        }, Arguments);
        Assert.Equal(SetupResult.Done, result);
        Assert.Equal(["stage", "wait", "swap", "confirm --background", "drop", "register 1.1.0 False", "clean"], _setup.Steps);
    }

    [Fact]
    public void The_same_version_can_be_installed_again_but_is_no_update()
    {
        _setup.InstalledVersion = New;
        Assert.Equal(SetupResult.Done, Runner.Install(Arguments));
        Assert.Equal(SetupResult.NewerInstalled, Runner.Update(() => true, Arguments));
    }

    [Fact]
    public void Never_goes_back_to_an_older_version()
    {
        _setup.InstalledVersion = new Version(1, 2, 0);
        Assert.Equal(SetupResult.NewerInstalled, Runner.Install(Arguments));
        Assert.Equal(SetupResult.NewerInstalled, Runner.Update(() => throw new InvalidOperationException("must not get ready"), Arguments));
        Assert.Equal(["clean", "clean"], _setup.Steps);
    }

    [Fact]
    public void An_open_app_is_left_alone_when_it_does_not_quit()
    {
        _setup.Fails = "stop";
        Assert.Equal(SetupResult.AppStillRunning, Runner.Install(Arguments));
        Assert.Equal(SetupResult.FailedAndClosed, Runner.Update(() => false, Arguments));
        Assert.DoesNotContain("swap", _setup.Steps);
    }

    [Fact]
    public void A_failed_copy_changes_nothing()
    {
        _setup.Fails = "stage";
        Assert.Equal(SetupResult.Failed, Runner.Update(() => throw new InvalidOperationException("must not get ready"), Arguments));
        Assert.Equal(["stage", "clean"], _setup.Steps);
        Assert.Single(_failures);
    }

    [Fact]
    public void A_failed_swap_starts_the_old_version_again()
    {
        _setup.Fails = "swap";
        Assert.Equal(SetupResult.Failed, Runner.Update(() => true, Arguments));
        Assert.Equal(["stage", "swap", "start --failed --background", "clean"], _setup.Steps);
    }

    [Fact]
    public void A_version_that_does_not_work_is_replaced_by_the_old_one()
    {
        _setup.Fails = "confirm";
        Assert.Equal(SetupResult.Failed, Runner.Update(() => true, Arguments));
        Assert.Equal(["stage", "swap", "confirm --background", "restore", "start --failed --background", "clean"], _setup.Steps);
    }

    [Fact]
    public void A_first_version_that_does_not_work_is_removed()
    {
        _setup.InstalledVersion = null;
        _setup.Fails = "confirm";
        Assert.Equal(SetupResult.FailedAndClosed, Runner.Install(Arguments));
        Assert.Equal(["stage", "stop", "swap", "confirm --background", "restore", "clean"], _setup.Steps);
    }

    [Fact]
    public void The_old_version_is_kept_when_it_could_not_be_put_back()
    {
        _setup.Fails = "confirm";
        _setup.AlsoFails = "restore";
        Assert.Equal(SetupResult.Failed, Runner.Update(() => true, Arguments));
        Assert.DoesNotContain("drop", _setup.Steps);
        Assert.Contains("start --failed --background", _setup.Steps);
    }

    [Fact]
    public void A_version_that_Windows_refuses_to_start_is_replaced_by_the_old_one()
    {
        _setup.Fails = "confirm";
        _setup.Throws = true;
        Assert.Equal(SetupResult.Failed, Runner.Update(() => true, Arguments));
        Assert.Equal(["stage", "swap", "confirm --background", "restore", "start --failed --background", "clean"], _setup.Steps);
    }

    [Theory]
    [InlineData("swap")]
    [InlineData("confirm")]
    public void Says_when_no_version_is_open_any_more(string problem)
    {
        _setup.Fails = problem;
        _setup.AlsoFails = "start";
        Assert.Equal(SetupResult.FailedAndClosed, Runner.Update(() => true, Arguments));
    }

    [Fact]
    public void Missing_entries_do_not_undo_a_working_version()
    {
        _setup.Fails = "register";
        Assert.Equal(SetupResult.Done, Runner.Update(() => true, Arguments));
        Assert.Single(_failures);
    }

    private sealed class FakeSetup : IInstallFolder, ISetupHost
    {
        public List<string> Steps { get; } = [];

        public string? Fails { get; set; }

        public string? AlsoFails { get; set; }

        public bool Throws { get; set; }

        public Version? InstalledVersion { get; set; } = new(1, 0, 0);

        public void Stage() => Do("stage");

        public void Swap() => Do("swap");

        public void Restore() => Do("restore");

        public void DropPrevious() => Do("drop");

        public void CleanUp() => Do("clean");

        public bool StopRunningApp() => Try("stop");

        public bool StartAndConfirm(IReadOnlyList<string> arguments) => Try("confirm", string.Join(' ', arguments));

        public void Start(IReadOnlyList<string> arguments) => Do("start", string.Join(' ', arguments));

        public void Register(Version version, bool addShortcut) => Do("register", $"{version} {addShortcut}");

        private void Do(string step, string details = "")
        {
            if (!Try(step, details))
            {
                throw new IOException(step);
            }
        }

        private bool Try(string step, string details = "")
        {
            Steps.Add($"{step} {details}".TrimEnd());
            var works = step != Fails && step != AlsoFails;
            return works || !Throws ? works : throw new InvalidOperationException(step);
        }
    }
}
