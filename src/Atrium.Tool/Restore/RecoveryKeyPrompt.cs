// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Backup.Format.Recovery;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;

namespace Atrium.Tool.Restore;

/// <summary>
/// Reads the recovery key typed by the administrator (hidden while typing when the input is a console, otherwise one line from the
/// redirected input) and turns it into the key pair. A key that is mistyped (checksum group) or not a key at all is exit 9, before
/// anything is changed. The text is never logged or kept.
/// </summary>
public static class RecoveryKeyPrompt
{
    private const string Question = "Recovery key: ";

    public static RecoveryKeyPair Read(TextReader input, TextWriter output, bool interactive)
    {
        output.Write(Question);
        var typed = interactive ? ReadHidden(output) : input.ReadLine();
        return Parse(typed);
    }

    public static RecoveryKeyPair Parse(string? typed)
    {
        if (string.IsNullOrWhiteSpace(typed))
        {
            throw new AtriumToolException(AtriumExitCode.RecoveryKeyMismatch, "No recovery key was typed. Nothing was changed.");
        }

        try
        {
            return RecoveryKeyPair.FromScalar(RecoveryKeyText.Parse(typed));
        }
        catch (RecoveryKeyFormatException failure)
        {
            throw new AtriumToolException(AtriumExitCode.RecoveryKeyMismatch, $"The recovery key was not typed correctly ({failure.Message}). Nothing was changed.");
        }
    }

    private static string ReadHidden(TextWriter output)
    {
        var text = new System.Text.StringBuilder();
        while (Console.ReadKey(intercept: true) is var key && key.Key != ConsoleKey.Enter)
        {
            if (key.Key == ConsoleKey.Backspace)
            {
                if (text.Length > 0)
                {
                    text.Length--;
                }
            }
            else
            {
                text.Append(key.KeyChar);
            }
        }

        output.WriteLine();
        return text.ToString();
    }
}
