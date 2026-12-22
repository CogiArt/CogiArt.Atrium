// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Atrium.Tool.Constants;
using Atrium.Tool.Paths;

namespace Atrium.Tool.Speech;

/// <summary>
/// The speech service's client key file: one line "&lt;app&gt; &lt;sha256-hex of its key&gt;" per registered app below a comment header,
/// rendered whole and atomically and kept to the speech folder's ACL. Only hashes are stored; the plain key goes to the app's secrets.
/// The speech service drops the whole list on one bad line, so names follow its rule (lowercase letter, then 1-31 letters or digits),
/// hashes are 64 lowercase hex digits, and a line that breaks either rule is dropped at the next write.
/// </summary>
/// <param name="layout">Folders of this installation.</param>
/// <param name="acl">Sets the file's ACL after each write.</param>
public sealed partial class SpeechClientFile(AtriumLayout layout, IAclWriter acl)
{
    private const char Separator = ' ';
    private const char CommentStart = '#';
    private const char LineEnd = '\n';
    private const int FieldsPerLine = 2;
    private static readonly UTF8Encoding Utf8WithoutBom = new(encoderShouldEmitUTF8Identifier: false);

    public string Path => System.IO.Path.Combine(layout.Speech, AtriumPaths.SpeechClientsFile);

    public static bool IsValidName(string app) => ClientName().IsMatch(app);

    public static string Hash(string key) => Convert.ToHexStringLower(SHA256.HashData(Utf8WithoutBom.GetBytes(key)));

    public bool Contains(string app) => Read().ContainsKey(app);

    public bool Matches(string app, string key) => Read().TryGetValue(app, out var hash) && string.Equals(hash, Hash(key), StringComparison.Ordinal);

    public void Set(string app, string hash)
    {
        if (!IsValidName(app))
        {
            throw new ArgumentException($"'{app}' is not a valid speech client name.", nameof(app));
        }

        if (!HashPattern().IsMatch(hash))
        {
            throw new ArgumentException("The speech client hash must be 64 lowercase hex digits.", nameof(hash));
        }

        var clients = Read();
        clients[app] = hash;
        Write(clients);
    }

    public void Remove(string app)
    {
        if (!File.Exists(Path))
        {
            return;
        }

        var clients = Read();
        if (clients.Remove(app))
        {
            Write(clients);
        }
    }

    private Dictionary<string, string> Read()
    {
        var clients = new Dictionary<string, string>(StringComparer.Ordinal);
        PathGuard.EnsureNoReparsePoint(Path);
        if (!File.Exists(Path))
        {
            return clients;
        }

        foreach (var line in UnlockedFile.ReadAllText(Path).Split(LineEnd))
        {
            var text = line.Trim();
            if (text.Length == 0 || text[0] == CommentStart)
            {
                continue;
            }

            var parts = text.Split(Separator, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == FieldsPerLine && IsValidName(parts[0]) && HashPattern().IsMatch(parts[1]))
            {
                clients[parts[0]] = parts[1];
            }
        }

        return clients;
    }

    private void Write(Dictionary<string, string> clients)
    {
        var text = new StringBuilder(SpeechServiceProvisioner.ClientsHeader);
        foreach (var (app, hash) in clients.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            text.Append(app).Append(Separator).Append(hash).Append(LineEnd);
        }

        AtomicFile.Write(Path, Utf8WithoutBom.GetBytes(text.ToString()), overwrite: true, OperatingSystem.IsWindows() ? null : Protect);
        Protect(Path);
    }

    private void Protect(string path) => acl.SetExclusiveFile(path, SpeechServiceProvisioner.SpeechFolderAcl);

    [GeneratedRegex("^[a-z][a-z0-9]{1,31}\\z", RegexOptions.CultureInvariant)]
    private static partial Regex ClientName();

    [GeneratedRegex("^[0-9a-f]{64}\\z", RegexOptions.CultureInvariant)]
    private static partial Regex HashPattern();
}
