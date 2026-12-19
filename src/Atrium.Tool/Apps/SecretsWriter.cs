// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Paths;
using Atrium.Tool.Registry;

namespace Atrium.Tool.Apps;

/// <summary>
/// Writes an app's own credentials to its <c>--secrets-out</c> target. <see cref="Validate"/> changes nothing and is called before any
/// database change, so a refused target never leaves a rotated password that no file holds. It refuses a reparse point in the path, a
/// short (8.3) name or alternate data stream, an existing file, a target inside or around Atrium's folders, the app's own key ring
/// folder, or another registered app's secrets, key ring or key ring certificate folders, and whatever the platform part refuses
/// (others able to write the target or replace one of its parents).
/// <see cref="Write"/> repeats the platform check, so a folder planted after the validation is refused as well. Apps are told apart by
/// id; the reserved instance field is always null in the first cut.
/// </summary>
/// <param name="layout">Folders of this installation, which a target may never overlap.</param>
public abstract class SecretsWriter(AtriumLayout layout)
{
    private const char ShortNameMarker = '~';
    private const char StreamSeparator = ':';
    private const int DriveSpecifierLength = 2;

    public void Validate(string target, AppId app, IReadOnlyList<AppEntry> registeredApps)
    {
        PathGuard.EnsureNoReparsePoint(target);
        var full = FolderOverlap.Normalize(target);
        if (full.Contains(ShortNameMarker, StringComparison.Ordinal)
            || full.IndexOf(StreamSeparator, DriveSpecifierLength) >= 0
            || File.Exists(full))
        {
            throw new AtriumToolException(AtriumExitCode.Error, $"The secrets target '{full}' must be a folder given by its full long name; nothing was written.");
        }

        var own = registeredApps.FirstOrDefault(entry => string.Equals(entry.Id, app.Value, StringComparison.Ordinal));
        var reserved = AppFolders.ForeignTo(app, registeredApps, layout).Concat(new[] { own?.KeyringDir }.OfType<string>());
        var clash = FolderOverlap.FirstClash(full, reserved);
        if (clash is not null)
        {
            throw new AtriumToolException(AtriumExitCode.Error, $"The secrets target '{full}' overlaps '{clash}'; it must be a folder of its own. Nothing was written.");
        }

        ValidatePlatform(full);
    }

    public abstract void Write(string target, string serviceSid, IReadOnlyDictionary<string, string> values);

    public abstract bool HasConnectionString(string target);

    public abstract string? Read(string target, string name);

    public abstract void DeleteConnectionString(string target);

    protected abstract void ValidatePlatform(string target);

    protected static void EnsureKnownNames(IReadOnlyDictionary<string, string> values)
    {
        var unknown = values.Keys.FirstOrDefault(name => !SecretNames.All.Contains(name, StringComparer.Ordinal));
        if (unknown is not null)
        {
            throw new ArgumentException($"'{unknown}' is not a value Atrium writes.", nameof(values));
        }
    }
}
