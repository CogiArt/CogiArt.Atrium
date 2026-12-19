// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Paths;
using Atrium.Tool.Registry;

namespace Atrium.Tool.Apps;

/// <summary>
/// Folders an app's secrets or key ring may never overlap: Atrium's data root and program base, and every other registered app's
/// secrets, key ring and key ring certificate folders. Apps are told apart by id; the reserved instance field is always null in the
/// first cut.
/// </summary>
public static class AppFolders
{
    /// <param name="app">The app being registered.</param>
    /// <param name="registeredApps">All registered apps.</param>
    /// <param name="layout">Folders of this installation.</param>
    public static IEnumerable<string> ForeignTo(AppId app, IReadOnlyList<AppEntry> registeredApps, AtriumLayout layout)
    {
        yield return layout.Root;
        yield return layout.ProgramBase;
        foreach (var other in registeredApps.Where(entry => !string.Equals(entry.Id, app.Value, StringComparison.Ordinal)))
        {
            var folders = new[] { other.CredentialsDir, other.KeyringDir, ParentOf(other.KeyringCertFile), ParentOf(other.KeyringCertPasswordFile) };
            foreach (var folder in folders.OfType<string>())
            {
                yield return folder;
            }
        }
    }

    public static string? ParentOf(string? file) => file is null ? null : Path.GetDirectoryName(file);
}
