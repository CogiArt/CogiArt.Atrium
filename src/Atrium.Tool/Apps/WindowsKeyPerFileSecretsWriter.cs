// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Text;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Paths;

namespace Atrium.Tool.Apps;

/// <summary>
/// Windows secrets as a key-per-file folder: one file per value, UTF-8 without BOM and without a trailing newline, written with
/// <see cref="AtomicFile"/>. The folder gets its protected ACL (SYSTEM and Administrators full control, the app's service account read)
/// before any file is created, and each file the same ACL. Files this run did not write, such as the app's own key ring password, are
/// kept. A target is accepted only if no parent can be deleted, renamed or re-permissioned by anyone but SYSTEM and Administrators, and,
/// if it exists, only SYSTEM and Administrators can write the folder and every file in it and nothing inside is a junction or link.
/// </summary>
/// <param name="layout">Folders of this installation, which a target may never overlap.</param>
/// <param name="acl">Checks the target and its parents and sets the ACLs.</param>
public sealed class WindowsKeyPerFileSecretsWriter(AtriumLayout layout, IAclWriter acl) : SecretsWriter(layout)
{
    private static readonly UTF8Encoding Utf8WithoutBom = new(encoderShouldEmitUTF8Identifier: false);

    public override void Write(string target, string serviceSid, IReadOnlyDictionary<string, string> values)
    {
        EnsureKnownNames(values);
        var spec = new AclSpec([WellKnownSids.LocalSystem, WellKnownSids.Administrators], [], [ServiceSid.Require(serviceSid)], WellKnownSids.Administrators);
        ValidatePlatform(Path.GetFullPath(target));
        acl.SetExclusive(target, spec);
        foreach (var (name, value) in values)
        {
            var path = Path.Combine(target, name);
            AtomicFile.Write(path, Utf8WithoutBom.GetBytes(value), overwrite: true);
            acl.SetExclusiveFile(path, spec);
        }
    }

    public override bool HasConnectionString(string target) => File.Exists(ConnectionStringPath(target));

    public override string? Read(string target, string name)
    {
        var path = Path.Combine(target, name);
        PathGuard.EnsureNoReparsePoint(path);
        return File.Exists(path) ? File.ReadAllText(path, Utf8WithoutBom) : null;
    }

    public override void DeleteConnectionString(string target) => File.Delete(ConnectionStringPath(target));

    protected override void ValidatePlatform(string target)
    {
        acl.EnsureParentsCannotBeReplaced(target);
        if (!Directory.Exists(target))
        {
            return;
        }

        acl.EnsureOnlyTrustedWriters(target);
        foreach (var entry in new DirectoryInfo(target).EnumerateFileSystemInfos())
        {
            if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint) || entry.LinkTarget is not null)
            {
                throw new AtriumToolException(AtriumExitCode.Error, $"'{entry.FullName}' is a junction or symbolic link; nothing was written.");
            }

            acl.EnsureOnlyTrustedWriters(entry.FullName);
        }
    }

    private static string ConnectionStringPath(string target)
    {
        var path = Path.Combine(target, SecretNames.ConnectionString);
        PathGuard.EnsureNoReparsePoint(path);
        return path;
    }
}
