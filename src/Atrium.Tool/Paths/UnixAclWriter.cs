// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Tool.Paths;

/// <summary>
/// Access rules on Linux: the same call sites as on Windows, expressed as modes of files that root owns. A spec without readers means
/// the folder is 0700 and its files 0600 (root only); a spec with readers means 0755 and 0644. Marking integrity levels and the
/// tree-reset calls have no Linux counterpart; the parent-replacement checks are covered by the root-only folders.
/// </summary>
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class UnixAclWriter : IAclWriter
{
    private const UnixFileMode RootOnlyFolder = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
    private const UnixFileMode RootOnlyFile = UnixFileMode.UserRead | UnixFileMode.UserWrite;
    private const UnixFileMode ReadableFolder = RootOnlyFolder | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute;
    private const UnixFileMode ReadableFile = RootOnlyFile | UnixFileMode.GroupRead | UnixFileMode.OtherRead;

    public void SetExclusive(string path, AclSpec spec)
    {
        Directory.CreateDirectory(path);
        File.SetUnixFileMode(path, IsReadable(spec) ? ReadableFolder : RootOnlyFolder);
    }

    public void SetExclusiveFile(string path, AclSpec spec) => File.SetUnixFileMode(path, IsReadable(spec) ? ReadableFile : RootOnlyFile);

    public void LabelHighIntegrity(string path, bool noReadUp)
    {
    }

    public void ResetTree(string path)
    {
    }

    public void EnsureOnlyTrustedWriters(string path)
    {
    }

    public void EnsureParentsCannotBeReplaced(string path)
    {
    }

    private static bool IsReadable(AclSpec spec) => spec.ReadSids.Count > 0 || spec.ListSids is { Count: > 0 };
}
