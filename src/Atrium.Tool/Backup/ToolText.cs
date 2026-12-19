// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Text;

namespace Atrium.Tool.Backup;

/// <summary>
/// Makes text that came from a tool or from an untrusted database safe to print: control characters (terminal escape sequences) become
/// a question mark, line breaks and tabs stay.
/// </summary>
public static class ToolText
{
    public static string Clean(string text)
    {
        var clean = new StringBuilder(text.Length);
        foreach (var character in text)
        {
            clean.Append(char.IsControl(character) && character is not ('\n' or '\r' or '\t') ? '?' : character);
        }

        return clean.ToString();
    }
}
