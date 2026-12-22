// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Text.Json;
using System.Text.Json.Serialization;
using Atrium.Tool.Constants;
using Atrium.Tool.Paths;

namespace Atrium.Tool.Backup;

/// <summary>
/// backups\&lt;app&gt;\index.json (schema atrium.backup-index.v1.json), written atomically by the tool and readable by the app. It is always
/// rebuilt from the file names in the folder (never from what the app wrote in app-made\), so a damaged or deleted index heals itself.
/// Sizes and verify states come from the previous index when the file is known there, otherwise "unverified".
/// </summary>
public static class BackupIndexStore
{
    public const string Unverified = "unverified";
    public const string Verified = "verified";
    public const string Failed = "failed";
    private const int SchemaVersion = 1;

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { WriteIndented = true, DefaultIgnoreCondition = JsonIgnoreCondition.Never };

    public static IndexFile Read(string appFolder, string app)
    {
        var path = Path.Combine(appFolder, AtriumNames.BackupIndexFile);
        try
        {
            PathGuard.EnsureNoReparsePoint(path);
            return File.Exists(path) ? JsonSerializer.Deserialize<IndexFile>(UnlockedFile.ReadAllBytes(path), Options) ?? Empty(app) : Empty(app);
        }
        catch (JsonException)
        {
            return Empty(app);
        }
    }

    public static void Write(string appFolder, IndexFile index)
    {
        var path = Path.Combine(appFolder, AtriumNames.BackupIndexFile);
        PathGuard.EnsureNoReparsePoint(path);
        AtomicFile.Write(path, JsonSerializer.SerializeToUtf8Bytes(index, Options), overwrite: true);
    }

    public static IndexFile Rebuild(string appFolder, string app, IndexFile previous, Func<string, IReadOnlyList<string>?> wrapsOf)
    {
        var known = previous.Backups.ToDictionary(entry => entry.File, StringComparer.Ordinal);
        var entries = new List<IndexEntry>();
        foreach (var path in Directory.EnumerateFiles(appFolder, "*" + AtriumNames.BackupFileExtension))
        {
            var info = new FileInfo(path);
            if (BackupFileName.TryParse(info.Name) is not { } name || name.App != app || info.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                continue;
            }

            if (known.TryGetValue(info.Name, out var existing))
            {
                entries.Add(existing with { SizeBytes = info.Length });
            }
            else if (wrapsOf(path) is { Count: > 0 } wraps)
            {
                entries.Add(new IndexEntry(info.Name, name.CreatedAt, name.Reason, info.Length, Unverified, wraps));
            }
        }

        return new IndexFile(SchemaVersion, app, [.. entries.OrderBy(entry => entry.CreatedAt)]);
    }

    private static IndexFile Empty(string app) => new(SchemaVersion, app, []);

    public sealed record IndexFile(int SchemaVersion, string App, IReadOnlyList<IndexEntry> Backups);

    public sealed record IndexEntry(string File, DateTimeOffset CreatedAt, string Reason, long SizeBytes, string VerifyState, IReadOnlyList<string> Wraps);
}
