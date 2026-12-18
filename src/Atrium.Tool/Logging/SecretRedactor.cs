// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Text.RegularExpressions;

namespace Atrium.Tool.Logging;

/// <summary>
/// Replaces every registered secret (longest first, also without surrounding whitespace), every password assignment such as
/// Password=, SSL Password=, PGPASSWORD= or "password": (quoted values may hold any character) and the password of a URI, up to
/// the last '@' before the host, by a mask before a log sink sees the text.
/// Components register each secret as soon as they generate or read it.
/// </summary>
public sealed partial class SecretRedactor
{
    public const string Mask = "***";

    private const string KeyGroup = "key";
    private const string SeparatorGroup = "separator";
    private const string PrefixGroup = "prefix";

    private readonly Lock _gate = new();
    private string[] _secrets = [];

    public void Register(string secret)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(secret);
        lock (_gate)
        {
            _secrets = _secrets
                .Append(secret)
                .Append(secret.Trim())
                .Distinct(StringComparer.Ordinal)
                .OrderByDescending(value => value.Length)
                .ToArray();
        }
    }

    public string Redact(string text)
    {
        var result = text;
        foreach (var secret in Volatile.Read(ref _secrets))
        {
            result = result.Replace(secret, Mask, StringComparison.Ordinal);
        }

        result = PasswordAssignment().Replace(result, match => match.Groups[KeyGroup].Value + match.Groups[SeparatorGroup].Value + Mask);
        return UriPassword().Replace(result, match => match.Groups[PrefixGroup].Value + Mask);
    }

    [GeneratedRegex("""(?<key>(?:password|passwd|pwd|psw)["'\\]*)(?<separator>\s*[=:]\s*)(?:"(?:[^"\\]|\\.|"")*"?|'(?:[^']|'')*'?|[^;\r\n]*)""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PasswordAssignment();

    [GeneratedRegex("""(?<![A-Za-z0-9+.-])(?<prefix>[A-Za-z][A-Za-z0-9+.-]*://[^:/@\s]*:)\S*(?=@[^@/\s]*(?:[/?#]|\s|$))""", RegexOptions.CultureInvariant)]
    private static partial Regex UriPassword();
}
