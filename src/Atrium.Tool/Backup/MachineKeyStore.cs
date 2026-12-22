// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Security.Cryptography;
using Atrium.Backup.Format.Constants;
using Atrium.Tool.Apps;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Paths;

namespace Atrium.Tool.Backup;

/// <summary>
/// The machine key ring: 256-bit keys in admin\machine-keys\machine-&lt;n&gt;.key, protected at rest (DPAPI machine scope on Windows), that
/// open wrap 1 of every backup written on this computer. The newest key seals new backups, older ones stay to open old backups. A key
/// file that cannot be read back is refused and never replaced, because a new key would leave earlier backups without their wrap 1.
/// </summary>
/// <param name="layout">Folders of this installation.</param>
/// <param name="protector">Protects a key at rest.</param>
/// <param name="acl">Sets the administrator-only ACL of the folder and files.</param>
public sealed class MachineKeyStore(AtriumLayout layout, IKeyProtector protector, IAclWriter acl)
{
    private const string IdPrefix = "machine-";

    public (string Id, byte[] Key) Current()
    {
        var folder = Folder();
        var newest = Directory.Exists(folder)
            ? Directory.EnumerateFiles(folder, IdPrefix + "*" + AtriumPaths.AppKeyExtension).Select(Path.GetFileNameWithoutExtension).OfType<string>().Where(IsId).OrderBy(NumberOf).LastOrDefault()
            : null;
        return newest is null ? Create(IdPrefix + "1") : (newest, Read(newest));
    }

    public byte[]? Find(string id) => IsId(id) && File.Exists(PathOf(id)) ? Read(id) : null;

    private static int NumberOf(string id) => int.Parse(id.AsSpan(IdPrefix.Length), System.Globalization.CultureInfo.InvariantCulture);

    private static bool IsId(string id) => id.StartsWith(IdPrefix, StringComparison.Ordinal) && id.Skip(IdPrefix.Length).All(char.IsAsciiDigit) && id.Length > IdPrefix.Length;

    private (string Id, byte[] Key) Create(string id)
    {
        acl.SetExclusive(Folder(), WindowsAtriumLayout.AdminAcl);
        var key = RandomNumberGenerator.GetBytes(BackupFormatConstants.KeySizeBytes);
        PathGuard.EnsureNoReparsePoint(PathOf(id));
        if (AtomicFile.Write(PathOf(id), protector.Protect(key), overwrite: false, PrivateFile.KeepOwnerOnly))
        {
            acl.SetExclusiveFile(PathOf(id), WindowsAtriumLayout.AdminAcl);
            return (id, key);
        }

        return (id, Read(id));
    }

    private byte[] Read(string id)
    {
        PathGuard.EnsureNoReparsePoint(PathOf(id));
        acl.SetExclusiveFile(PathOf(id), WindowsAtriumLayout.AdminAcl);
        var key = protector.Unprotect(File.ReadAllBytes(PathOf(id)));
        return key.Length == BackupFormatConstants.KeySizeBytes
            ? key
            : throw new AtriumToolException(AtriumExitCode.Error, $"The machine key file {PathOf(id)} is damaged; it was left as it is.");
    }

    private string Folder() => Path.Combine(layout.Admin, AtriumPaths.MachineKeysFolder);

    private string PathOf(string id) => Path.Combine(Folder(), id + AtriumPaths.AppKeyExtension);
}
