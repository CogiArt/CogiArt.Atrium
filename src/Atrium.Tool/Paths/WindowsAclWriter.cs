// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Platform.Windows;

namespace Atrium.Tool.Paths;

/// <summary>
/// Creates a folder with, or resets an existing folder or file to, exactly the given protected access list (no inherited entries).
/// Refuses (exit 1) a reparse point anywhere in the path, a missing parent folder, and a folder owned by an account outside the
/// trusted owners (by default SYSTEM, Administrators, TrustedInstaller), because a folder pre-created by an ordinary user may hide
/// links inside. The owner is checked after creation as well, so a folder planted between the existence check and the creation is
/// refused too.
/// </summary>
/// <param name="trustedOwners">Owners an existing folder may have; tests add the running account.</param>
[SupportedOSPlatform("windows")]
public sealed class WindowsAclWriter(IReadOnlyList<string>? trustedOwners = null) : IAclWriter
{
    private const InheritanceFlags Inherited = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;

    private readonly IReadOnlyList<string> _trustedOwners =
        trustedOwners ?? [WellKnownSids.LocalSystem, WellKnownSids.Administrators, WellKnownSids.TrustedInstaller];

    public void SetExclusive(string path, AclSpec spec)
    {
        PathGuard.EnsureNoReparsePoint(path);
        var directory = new DirectoryInfo(Path.GetFullPath(path));
        if (directory.Parent is not { Exists: true })
        {
            throw new AtriumToolException(AtriumExitCode.Error, $"The parent folder of '{directory.FullName}' does not exist; nothing was changed.");
        }

        var security = new DirectorySecurity();
        Fill(security, spec, Inherited);
        foreach (var sid in spec.ListSids ?? [])
        {
            security.AddAccessRule(new FileSystemAccessRule(
                new SecurityIdentifier(sid), FileSystemRights.ReadAndExecute, InheritanceFlags.None, PropagationFlags.None, AccessControlType.Allow));
        }

        if (!directory.Exists)
        {
            directory.Create(security);
        }

        EnsureTrustedOwner(directory.FullName, directory.GetAccessControl(AccessControlSections.Owner));
        directory.SetAccessControl(security);
        PathGuard.EnsureNoReparsePoint(path);
    }

    public void SetExclusiveFile(string path, AclSpec spec)
    {
        PathGuard.EnsureNoReparsePoint(path);
        var file = new FileInfo(path);
        var security = new FileSecurity();
        Fill(security, spec, InheritanceFlags.None);
        file.SetAccessControl(security);
    }

    public void LabelHighIntegrity(string path, bool noReadUp)
    {
        PathGuard.EnsureNoReparsePoint(path);
        MandatoryLabel.SetHigh(path, noReadUp);
    }

    public void ResetTree(string path)
    {
        PathGuard.EnsureNoReparsePoint(path);
        var administrators = new SecurityIdentifier(WellKnownSids.Administrators);
        var options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0, IgnoreInaccessible = false };
        foreach (var entry in new DirectoryInfo(path).EnumerateFileSystemInfos("*", options))
        {
            if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint) || entry.LinkTarget is not null)
            {
                throw new AtriumToolException(AtriumExitCode.Error, $"'{entry.FullName}' is a junction or symbolic link; nothing further was changed.");
            }

            FileSystemSecurity security = entry is DirectoryInfo ? new DirectorySecurity() : new FileSecurity();
            security.SetOwner(administrators);
            security.SetAccessRuleProtection(false, false);
            if (entry is DirectoryInfo directory)
            {
                directory.SetAccessControl((DirectorySecurity)security);
            }
            else
            {
                ((FileInfo)entry).SetAccessControl((FileSecurity)security);
            }
        }
    }

    private static void Fill(FileSystemSecurity security, AclSpec spec, InheritanceFlags inheritance)
    {
        security.SetAccessRuleProtection(true, false);
        if (spec.OwnerSid is not null)
        {
            security.SetOwner(new SecurityIdentifier(spec.OwnerSid));
        }

        AddRules(security, spec.FullControlSids, FileSystemRights.FullControl, inheritance);
        AddRules(security, spec.ModifySids, FileSystemRights.Modify, inheritance);
        AddRules(security, spec.ReadSids, FileSystemRights.ReadAndExecute, inheritance);
    }

    private static void AddRules(FileSystemSecurity security, IEnumerable<string> sids, FileSystemRights rights, InheritanceFlags inheritance)
    {
        foreach (var sid in sids)
        {
            security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(sid), rights, inheritance, PropagationFlags.None, AccessControlType.Allow));
        }
    }

    private void EnsureTrustedOwner(string path, FileSystemSecurity current)
    {
        var owner = current.GetOwner(typeof(SecurityIdentifier))?.Value;
        if (owner is null || !_trustedOwners.Contains(owner, StringComparer.OrdinalIgnoreCase))
        {
            throw new AtriumToolException(
                AtriumExitCode.Error,
                $"'{path}' belongs to {owner ?? "nobody"}, not to an administrator; it may have been planted. Nothing was changed.");
        }
    }
}
