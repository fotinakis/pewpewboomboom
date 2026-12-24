using System.Text;

namespace PewPewBoomBoom.Release;

/// <summary>Asks for a passphrase without showing it.</summary>
/// <param name="readClipboard">The clipboard's text. Some terminals hand Ctrl+V to the program instead of pasting.</param>
public sealed class PassphrasePrompt(Func<ConsoleKeyInfo> readKey, Func<string?> readClipboard, Action<string> write)
{
    public const int MinimumLength = 12;

    /// <summary>Asks twice, so a typing mistake can't lock the backup.</summary>
    public string ReadTwice()
    {
        var passphrase = Read("New passphrase: ");
        if (passphrase.Length < MinimumLength)
        {
            throw new ReleaseException($"The passphrase is too short. Use at least {MinimumLength} characters.");
        }

        return Read("Again: ") == passphrase ? passphrase : throw new ReleaseException("The two passphrases don't match.");
    }

    public string Read(string prompt)
    {
        write(prompt);
        var text = new StringBuilder();
        while (true)
        {
            var key = readKey();
            if (IsPaste(key))
            {
                text.Append([.. (readClipboard() ?? "").Where(c => !char.IsControl(c))]);
            }
            else if (key is { Key: ConsoleKey.Enter, KeyChar: not '\n' })
            {
                write("\n");
                if (text.Length > 0)
                {
                    return text.ToString();
                }

                // Pasted text can start with a line break, so the rest may still be coming.
                write($"Nothing entered. {prompt}");
            }
            else if (key.Key == ConsoleKey.Backspace)
            {
                text.Length = Math.Max(0, text.Length - 1);
            }
            else if (!char.IsControl(key.KeyChar))
            {
                text.Append(key.KeyChar);
            }
        }
    }

    private static bool IsPaste(ConsoleKeyInfo key) =>
        key is { Key: ConsoleKey.V, Modifiers: ConsoleModifiers.Control } or { Key: ConsoleKey.Insert, Modifiers: ConsoleModifiers.Shift };
}
