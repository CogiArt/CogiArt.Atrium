// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Paths;

namespace Atrium.Tool.Payload;

/// <summary>
/// Checks a payload folder completely before ensure changes anything: payload.json readable and for the expected runtime identifier,
/// every listed file present with its SHA-256, no file that is not listed, no junction or symbolic link anywhere, listed paths only
/// inside the folder, and every .exe/.dll built for the machine of the runtime identifier. Any problem is exit 1.
/// <see cref="VerifyAgainst"/> checks a folder against a manifest already held in memory (an installed copy, after the copy).
/// </summary>
public static partial class PayloadVerifier
{
    private const char Separator = '/';
    private const string SttExecutablePath = AtriumDefaults.SttPayloadFolder + "/" + ForeignServiceNames.SpeechExecutable;
    private static readonly string[] PeExtensions = [".exe", ".dll"];
    private static readonly string[] ForbiddenSegments = [string.Empty, ".", ".."];
    private static readonly char[] ForbiddenCharacters = ['\\', ':'];

    public static PayloadManifest Verify(string payloadDir, string expectedRid)
    {
        PathGuard.EnsureNoReparsePoint(payloadDir);
        var manifest = ReadManifest(Path.GetFullPath(payloadDir));
        VerifyAgainst(payloadDir, expectedRid, manifest);
        return manifest;
    }

    public static void VerifyAgainst(string payloadDir, string expectedRid, PayloadManifest manifest)
    {
        PathGuard.EnsureNoReparsePoint(payloadDir);
        var root = Path.GetFullPath(payloadDir);
        if (!string.Equals(manifest.Rid, expectedRid, StringComparison.Ordinal))
        {
            throw Fail($"The payload is built for {manifest.Rid}, this machine needs {expectedRid}.");
        }

        var listed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in manifest.Files)
        {
            if (!IsSafeRelativePath(file.Path) || !listed.TryAdd(Path.GetFullPath(Path.Combine(root, file.Path)), file.Path))
            {
                throw Fail($"payload.json lists the invalid or repeated path '{file.Path}'.");
            }
        }

        var present = Entries(root);
        var unlisted = present.Where(path => !listed.ContainsKey(path)).Select(path => Relative(root, path)).ToList();
        if (unlisted.Count > 0)
        {
            throw Fail($"The payload holds files payload.json does not list: {string.Join(", ", unlisted)}.");
        }

        CheckStt(manifest);
        foreach (var file in manifest.Files)
        {
            CheckFile(Path.Combine(root, file.Path), file, expectedRid);
        }
    }

    private static void CheckStt(PayloadManifest manifest)
    {
        if (manifest.Stt is not { } stt)
        {
            return;
        }

        var problem = !CommitPattern().IsMatch(stt.Commit ?? string.Empty) ? $"names the speech service commit '{stt.Commit}', which is no full commit hash"
            : !PayloadVersion.TryParse(stt.Version, out var version) || version < PayloadVersion.Parse(AtriumDefaults.SttFloorVersion)
                ? $"brings the speech service {stt.Version}, below the floor {AtriumDefaults.SttFloorVersion}"
            : !manifest.Files.Any(file => string.Equals(file.Path, SttExecutablePath, StringComparison.OrdinalIgnoreCase)) ? $"lists no {SttExecutablePath}"
            : null;
        if (problem is not null)
        {
            throw Fail($"payload.json {problem}.");
        }
    }

    private static PayloadManifest ReadManifest(string root)
    {
        var path = Path.Combine(root, PayloadManifest.FileName);
        try
        {
            return PayloadManifest.Parse(File.ReadAllText(path));
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or JsonException)
        {
            throw Fail($"{path} cannot be read: {failure.Message}");
        }
    }

    private static List<string> Entries(string root)
    {
        var options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0, IgnoreInaccessible = false };
        var files = new List<string>();
        foreach (var entry in new DirectoryInfo(root).EnumerateFileSystemInfos("*", options))
        {
            if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint) || entry.LinkTarget is not null)
            {
                throw Fail($"'{Relative(root, entry.FullName)}' is a junction or symbolic link.");
            }

            var isManifest = string.Equals(entry.FullName, Path.Combine(root, PayloadManifest.FileName), StringComparison.OrdinalIgnoreCase);
            if (entry is FileInfo && !isManifest)
            {
                files.Add(entry.FullName);
            }
        }

        return files;
    }

    private static void CheckFile(string path, PayloadFile file, string rid)
    {
        if (!File.Exists(path))
        {
            throw Fail($"{file.Path} is missing.");
        }

        string actual;
        using (var stream = File.OpenRead(path))
        {
            actual = Convert.ToHexStringLower(SHA256.HashData(stream));
        }

        if (!string.Equals(actual, file.Sha256, StringComparison.Ordinal))
        {
            throw Fail($"{file.Path} has SHA-256 {actual}, payload.json lists {file.Sha256}.");
        }

        if (PeExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase)
            && PeMachine.Read(path) is { } info && !PeMachine.RunsOn(info, rid))
        {
            throw Fail($"{file.Path} is built for machine 0x{info.Machine:X4}, not for {rid}.");
        }
    }

    private static bool IsSafeRelativePath(string path) =>
        !Path.IsPathRooted(path)
        && path.IndexOfAny(ForbiddenCharacters) < 0
        && !path.Any(char.IsControl)
        && path.Split(Separator).All(segment => !ForbiddenSegments.Contains(segment));

    private static string Relative(string root, string path) => Path.GetRelativePath(root, path).Replace(Path.DirectorySeparatorChar, Separator);

    private static AtriumToolException Fail(string reason) =>
        new(AtriumExitCode.Error, $"Payload refused: {reason} Nothing was changed.");

    [GeneratedRegex("^[0-9a-f]{40}\\z", RegexOptions.CultureInvariant)]
    private static partial Regex CommitPattern();
}
