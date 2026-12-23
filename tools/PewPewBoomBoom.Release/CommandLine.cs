namespace PewPewBoomBoom.Release;

public enum Job
{
    Push,
    Release,
    CreateKey,
    BackUpKey,
    RestoreKey,
}

/// <param name="Value">The version to release, or the backup file.</param>
public sealed record CommandLine(Job Job, string Value = "", string Notes = "", bool Rehearse = false)
{
    public const string Usage = """
        push
        release <version> [--notes <text>] [--rehearse]
        key create
        key backup <file>
        key restore <file>
        """;

    /// <returns>Null when the arguments make no sense.</returns>
    public static CommandLine? Parse(string[] arguments) => arguments switch
    {
        ["push"] => new(Job.Push),
        ["release", var version, .. var options] => ParseRelease(new(Job.Release, version, $"PewPewBoomBoom {version}"), options),
        ["key", "create"] => new(Job.CreateKey),
        ["key", "backup", var file] => new(Job.BackUpKey, file),
        ["key", "restore", var file] => new(Job.RestoreKey, file),
        _ => null,
    };

    private static CommandLine? ParseRelease(CommandLine line, string[] options) => options switch
    {
        [] => line,
        ["--rehearse", .. var rest] => ParseRelease(line with { Rehearse = true }, rest),
        ["--notes", var notes, .. var rest] => ParseRelease(line with { Notes = notes }, rest),
        _ => null,
    };
}
