// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Data.Common;
using System.Text;
using Atrium.Tool.Apps;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Paths;
using Npgsql;

namespace Atrium.Tool.Platform.Docker;

/// <summary>
/// Secrets of an app container as a key-per-file folder, the mount point of the app's secrets volume. The volume is treated as
/// hostile: before anything in it is read for keeping or written, <see cref="Claim"/> takes the folder away from the app (root,
/// 0700), so nothing can be swapped underneath; a run that does not finish puts the original owner and mode back; links are refused, only regular small files are read, files are replaced atomically
/// and never written through. The folder ends as 0500 and the files as 0400, both owned by the app's uid. The folder must be a mount
/// point (else the volume is not mounted, or the app could replace a subfolder of its volume by a link) and may not overlap Atrium's folders, the admin secret or another app's secrets.
/// </summary>
/// <param name="layout">Docker layout.</param>
/// <param name="permissions">Reads and sets owner and mode.</param>
/// <param name="mounts">Mount points of this container.</param>
/// <param name="adminPasswordFile">The mounted superuser secret, whose folder a target may never overlap.</param>
public sealed class DockerSecretsWriter(DockerAtriumLayout layout, IUnixPermissions permissions, IMountTable mounts, string adminPasswordFile) : SecretsWriter(layout)
{
    private const int MaxSecretBytes = 4096;
    private const UnixFileMode LockedFolder = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
    private const UnixFileMode AppFolder = UnixFileMode.UserRead | UnixFileMode.UserExecute;
    private const UnixFileMode AppFile = UnixFileMode.UserRead;
    private static readonly UTF8Encoding Utf8WithoutBom = new(encoderShouldEmitUTF8Identifier: false);

    public bool IsMounted(string target) => Directory.Exists(target) && mounts.IsMountPoint(target);

    public DockerSecretsClaim Claim(string target, UnixAccount account)
    {
        var original = permissions.Read(target);
        try
        {
            permissions.SetOwner(target, UnixAccount.Root);
            PathGuard.EnsureNoReparsePoint(target);
        }
        catch
        {
            permissions.SetOwner(target, original.Owner);
            throw;
        }

        var claim = new DockerSecretsClaim(
            () => Release(target, account, AppFolder),
            () => Release(target, original.Owner, original.Mode));
        try
        {
            permissions.SetMode(target, LockedFolder);
            EnsureNoLinks(target);
        }
        catch
        {
            claim.Dispose();
            throw;
        }

        return claim;
    }

    public override void Write(string target, string serviceSid, IReadOnlyDictionary<string, string> values)
    {
        EnsureKnownNames(values);
        var account = UnixAccount.Parse(serviceSid);
        foreach (var (name, value) in values)
        {
            var path = Path.Combine(target, name);
            AtomicFile.Write(path, Utf8WithoutBom.GetBytes(value), overwrite: true, PrivateFile.KeepOwnerOnly);
            permissions.SetMode(path, AppFile);
            permissions.SetOwner(path, account);
        }
    }

    public override bool HasConnectionString(string target) => File.Exists(Path.Combine(target, SecretNames.ConnectionString));

    public override string? Read(string target, string name)
    {
        var path = Path.Combine(target, name);
        PathGuard.EnsureNoReparsePoint(path);
        var file = new FileInfo(path);
        return file.Exists && file.Length is > 0 and <= MaxSecretBytes ? UnlockedFile.ReadAllText(path) : null;
    }

    public NpgsqlConnectionStringBuilder? ReadConnection(string target)
    {
        if (Read(target, SecretNames.ConnectionString) is not { } text)
        {
            return null;
        }

        try
        {
            return new NpgsqlConnectionStringBuilder(text);
        }
        catch (Exception unreadable) when (unreadable is ArgumentException or FormatException or DbException)
        {
            return null;
        }
    }

    public override void DeleteConnectionString(string target)
    {
        var path = Path.Combine(target, SecretNames.ConnectionString);
        PathGuard.EnsureNoReparsePoint(path);
        File.Delete(path);
    }

    private void Release(string target, UnixAccount owner, UnixFileMode mode)
    {
        permissions.SetMode(target, mode);
        permissions.SetOwner(target, owner);
    }

    protected override void ValidatePlatform(string target)
    {
        var reserved = new[] { layout.Admin, layout.Data, Path.GetDirectoryName(adminPasswordFile)! };
        if (FolderOverlap.FirstClash(target, reserved) is { } clash)
        {
            throw new AtriumToolException(AtriumExitCode.Error, $"The secrets target '{target}' overlaps '{clash}'; it must be a folder of its own. Nothing was written.");
        }

        if (!Directory.Exists(target))
        {
            throw new AtriumToolException(AtriumExitCode.Usage, $"The secrets folder '{target}' does not exist; mount the app's secrets volume there. Nothing was changed.");
        }

        if (!mounts.IsMountPoint(target))
        {
            throw new AtriumToolException(
                AtriumExitCode.Usage, $"'{target}' is not a mount point; mount the app's secrets volume exactly there (docker compose run -v <volume>:{target}). Nothing was changed.");
        }

        EnsureNoLinks(target);
    }

    private static void EnsureNoLinks(string target)
    {
        foreach (var entry in new DirectoryInfo(target).EnumerateFileSystemInfos())
        {
            if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint) || entry.LinkTarget is not null)
            {
                throw new AtriumToolException(AtriumExitCode.Error, $"'{entry.FullName}' is a junction or symbolic link; nothing was written.");
            }
        }
    }
}
