// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Constants;
using Atrium.Tool.Paths;
using Atrium.Tool.Processes;

namespace Atrium.Tool.Platform.Linux;

/// <summary>
/// Access rules for the speech client key file on Linux: whatever spec the shared code asks for, the file ends up 0640 owned by
/// root with the speech user's group, so only root and the speech service can read the hashes.
/// </summary>
/// <param name="runner">Runs chown.</param>
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class SpeechUnixAclWriter(IProcessRunner runner) : IAclWriter
{
    private const UnixFileMode FileMode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead;
    private static readonly TimeSpan CommandTimeout = TimeSpan.FromMinutes(1);

    public void SetExclusive(string path, AclSpec spec)
    {
    }

    public void SetExclusiveFile(string path, AclSpec spec)
    {
        File.SetUnixFileMode(path, FileMode);
        runner.Run("chown", ["root:" + AtriumNames.SpeechUser, path], CommandTimeout);
    }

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
}
