// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Security.Cryptography;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Paths;

namespace Atrium.Tool.Apps;

/// <summary>
/// Escrow of each app's backup key: 32 random bytes per app, created once and returned unchanged afterwards, stored protected in
/// admin\app-keys\&lt;app&gt;.key. A new key is written with <see cref="AtomicFile"/> and moved into place only if no key file exists yet;
/// when another process won that race its key is read and returned, so every caller gets the escrowed key. A key file that cannot be
/// read back as 32 bytes is refused and never replaced, because a new key would leave the app unable to open its earlier backups.
/// </summary>
/// <param name="layout">Folders of this installation.</param>
/// <param name="protector">Protects the key at rest (DPAPI machine scope on Windows).</param>
/// <param name="acl">Sets the administrator-only ACL of the key folder and file.</param>
public sealed class AppKeyStore(AtriumLayout layout, IKeyProtector protector, IAclWriter acl)
{
    private const int KeyBytes = 32;

    public byte[] GetOrCreate(AppId app)
    {
        var folder = Path.Combine(layout.Admin, AtriumPaths.AppKeysFolder);
        acl.SetExclusive(folder, WindowsAtriumLayout.AdminAcl);
        var path = Path.Combine(folder, app.Value + AtriumPaths.AppKeyExtension);
        PathGuard.EnsureNoReparsePoint(path);
        if (!File.Exists(path))
        {
            var created = RandomNumberGenerator.GetBytes(KeyBytes);
            if (AtomicFile.Write(path, protector.Protect(created), overwrite: false, PrivateFile.KeepOwnerOnly))
            {
                acl.SetExclusiveFile(path, WindowsAtriumLayout.AdminAcl);
                return created;
            }
        }

        acl.SetExclusiveFile(path, WindowsAtriumLayout.AdminAcl);
        var key = protector.Unprotect(File.ReadAllBytes(path));
        return key.Length == KeyBytes
            ? key
            : throw new AtriumToolException(AtriumExitCode.Error, $"The key file {path} is damaged; it was left as it is.");
    }
}
