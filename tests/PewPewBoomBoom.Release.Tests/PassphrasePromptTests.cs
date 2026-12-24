namespace PewPewBoomBoom.Release.Tests;

public class PassphrasePromptTests
{
    private const string Passphrase = "correct horse battery";
    private static readonly ConsoleKeyInfo Enter = new('\r', ConsoleKey.Enter, false, false, false);
    private static readonly ConsoleKeyInfo LineFeed = new('\n', ConsoleKey.Enter, false, false, true);
    private static readonly ConsoleKeyInfo Backspace = new('\b', ConsoleKey.Backspace, false, false, false);
    private static readonly ConsoleKeyInfo CtrlV = new('\x16', ConsoleKey.V, false, false, true);
    private static readonly ConsoleKeyInfo ShiftInsert = new('\0', ConsoleKey.Insert, true, false, false);

    private readonly StringWriter _shown = new();
    private string? _clipboard;

    private static ConsoleKeyInfo[] Type(string text) => [.. text.Select(c => new ConsoleKeyInfo(c, ConsoleKey.None, false, false, false))];

    private PassphrasePrompt Prompt(params ConsoleKeyInfo[] keys) => new(new Queue<ConsoleKeyInfo>(keys).Dequeue, () => _clipboard, _shown.Write);

    [Fact]
    public void Reads_typed_text_without_showing_it()
    {
        Assert.Equal(Passphrase, Prompt([.. Type(Passphrase + "x"), Backspace, Enter, .. Type(Passphrase), Enter]).ReadTwice());
        Assert.Equal("New passphrase: \nAgain: \n", _shown.ToString());
    }

    [Fact]
    public void Pastes_when_the_terminal_does_not()
    {
        _clipboard = Passphrase + "\r\n";
        Assert.Equal(Passphrase, Prompt(CtrlV, Enter, ShiftInsert, Enter).ReadTwice());
        Assert.DoesNotContain(Passphrase, _shown.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Line_breaks_around_pasted_text_do_not_count() =>
        Assert.Equal(Passphrase, Prompt([Enter, LineFeed, .. Type(Passphrase), Enter, LineFeed, .. Type(Passphrase), Enter]).ReadTwice());

    [Fact]
    public void Asks_again_when_nothing_was_entered()
    {
        Assert.Equal("abc", Prompt([CtrlV, Enter, .. Type("abc"), Enter]).Read("Passphrase: "));
        Assert.Equal("Passphrase: \nNothing entered. Passphrase: \n", _shown.ToString());
    }

    [Fact]
    public void Says_what_is_wrong()
    {
        var tooShort = Assert.Throws<ReleaseException>(() => Prompt([.. Type("elevenchars"), Enter]).ReadTwice());
        Assert.Contains("too short", tooShort.Message, StringComparison.Ordinal);
        var different = Assert.Throws<ReleaseException>(() => Prompt([.. Type(Passphrase), Enter, .. Type("something else"), Enter]).ReadTwice());
        Assert.Contains("don't match", different.Message, StringComparison.Ordinal);
    }
}
