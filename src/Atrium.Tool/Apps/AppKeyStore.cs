// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Globalization;
using System.Security.Cryptography;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Paths;

namespace Atrium.Tool.Apps;

/// <summary>
/// Escrow of each app's backup key: 32 random bytes per app, created once and returned unchanged afterwards, stored protected in
/// admin\app-keys\&lt;app&gt;.key. A new key goes to a uniquely named partial file, is flushed to disk and moved into place only if no key
/// file exists yet; when another process won that race its key is read and returned, so every caller gets the escrowed key. A key
/// file that cannot be read back as 32 bytes is refused and never replaced, because a new key would leave the app unable to open its
/// earlier backups.
/// </summary>
/// <param name="layout">Folders of this installation.</param>
/// <param name="protector">Protects the key at rest (DPAPI machine scope on Windows).</param>
/// <param name="acl">Sets the administrator-only ACL of the key folder and file.</param>
public sealed class AppKeyStore(AtriumLayout layout, IKeyProtector protector, IAclWriter acl)
{
    private const int KeyBytes = 32;
    private const string UniqueFormat = "N";

    public byte[] GetOrCreate(AppId app)
    {
        var folder = Path.Combine(layout.Admin, AtriumPaths.AppKeysFolder);
        acl.SetExclusive(folder, WindowsAtriumLayout.AdminAcl);
        var path = Path.Combine(folder, app.Value + AtriumPaths.AppKeyExtension);
        PathGuard.EnsureNoReparsePoint(path);
        if (!File.Exists(path) && TryCreate(path, out var created))
        {
            acl.SetExclusiveFile(path, WindowsAtriumLayout.AdminAcl);
            return created;
        }

        acl.SetExclusiveFile(path, WindowsAtriumLayout.AdminAcl);
        var key = protector.Unprotect(File.ReadAllBytes(path));
        return key.Length == KeyBytes
            ? key
            : throw new AtriumToolException(AtriumExitCode.Error, $"The key file {path} is damaged; it was left as it is.");
    }

    private bool TryCreate(string path, out byte[] key)
    {
        key = RandomNumberGenerator.GetBytes(KeyBytes);
        var partial = path + "." + Guid.NewGuid().ToString(UniqueFormat, CultureInfo.InvariantCulture) + AtriumNames.PartialSuffix;
        PathGuard.EnsureNoReparsePoint(partial);
        try
        {
            using (var stream = new FileStream(partial, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(protector.Protect(key));
                stream.Flush(flushToDisk: true);
            }

            try
            {
                File.Move(partial, path);
                return true;
            }
            catch (IOException) when (File.Exists(path))
            {
                return false;
            }
        }
        finally
        {
            File.Delete(partial);
        }
    }
}
