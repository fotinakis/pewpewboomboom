namespace PewPewBoomBoom.Release.Tests;

public class CommandLineTests
{
    [Fact]
    public void Reads_every_command()
    {
        Assert.Equal(new CommandLine(Job.Push), CommandLine.Parse(["push"]));
        Assert.Equal(new CommandLine(Job.Release, "1.2.3", "PewPewBoomBoom 1.2.3"), CommandLine.Parse(["release", "1.2.3"]));
        Assert.Equal(new CommandLine(Job.Release, "1.2.3", "Hi", true), CommandLine.Parse(["release", "1.2.3", "--notes", "Hi", "--rehearse"]));
        Assert.Equal(new CommandLine(Job.CreateKey), CommandLine.Parse(["key", "create"]));
        Assert.Equal(new CommandLine(Job.BackUpKey, "f"), CommandLine.Parse(["key", "backup", "f"]));
        Assert.Equal(new CommandLine(Job.RestoreKey, "f"), CommandLine.Parse(["key", "restore", "f"]));
    }

    [Theory]
    [InlineData]
    [InlineData("release")]
    [InlineData("release", "1.2.3", "--rehearsal")]
    [InlineData("release", "1.2.3", "--notes")]
    [InlineData("key")]
    [InlineData("push", "--force")]
    public void Refuses_anything_else(params string[] arguments) => Assert.Null(CommandLine.Parse(arguments));
}

public class CommandRunnerTests
{
    private readonly CommandRunner _runner = new(Path.GetTempPath());

    [Fact]
    public void Returns_what_a_program_printed() => Assert.StartsWith("git version", _runner.Read("git", "--version"), StringComparison.Ordinal);

    [Fact]
    public void A_failing_program_stops_the_work()
    {
        Assert.Throws<ReleaseException>(() => _runner.Read("git", "rev-parse", "--verify", "--quiet", "no-such-thing"));
        _runner.Run("git", "--version");
    }

    [Fact]
    public void A_missing_program_is_explained()
    {
        var problem = Assert.Throws<ReleaseException>(() => _runner.Read("ppbb-no-such-program"));
        Assert.Contains("ppbb-no-such-program", problem.Message, StringComparison.Ordinal);
    }
}
