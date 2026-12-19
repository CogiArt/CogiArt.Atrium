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
/// <remarks>The write check refuses a folder in which any account outside the trusted owners holds a write, delete, permission
/// or ownership right, inherited entries included, so an existing folder or file is never taken over with someone else's content in
/// it; the parent check refuses a parent that anyone else may delete, rename, re-permission or own, so a checked folder cannot be
/// swapped later. Create rights on a parent (as <c>Users</c> inherit under <c>C:\ProgramData</c>) are allowed there.</remarks>
/// <param name="trustedOwners">Owners an existing folder may have and the only accounts allowed to write into a checked folder; tests
/// add the running account.</param>
[SupportedOSPlatform("windows")]
public sealed class WindowsAclWriter(IReadOnlyList<string>? trustedOwners = null) : IAclWriter
{
    private const InheritanceFlags Inherited = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
    private const int GenericAll = 0x10000000;
    private const int GenericWrite = 0x40000000;
    private const int WriteMask = (int)(FileSystemRights.WriteData | FileSystemRights.AppendData | FileSystemRights.WriteExtendedAttributes
        | FileSystemRights.WriteAttributes | FileSystemRights.Delete | FileSystemRights.DeleteSubdirectoriesAndFiles
        | FileSystemRights.ChangePermissions | FileSystemRights.TakeOwnership) | GenericAll | GenericWrite;
    private const int ReplaceMask = (int)(FileSystemRights.Delete | FileSystemRights.DeleteSubdirectoriesAndFiles
        | FileSystemRights.ChangePermissions | FileSystemRights.TakeOwnership) | GenericAll;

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

    public void EnsureOnlyTrustedWriters(string path)
    {
        PathGuard.EnsureNoReparsePoint(path);
        EnsureNoUntrustedRights(path, WriteMask, "write");
    }

    public void EnsureParentsCannotBeReplaced(string path)
    {
        PathGuard.EnsureNoReparsePoint(path);
        for (var parent = Path.GetDirectoryName(Path.GetFullPath(path)); parent is not null; parent = Path.GetDirectoryName(parent))
        {
            if (Directory.Exists(parent))
            {
                EnsureNoUntrustedRights(parent, ReplaceMask, "delete, rename or re-permission");
            }
        }
    }

    private void EnsureNoUntrustedRights(string path, int mask, string what)
    {
        FileSystemSecurity security = Directory.Exists(path)
            ? new DirectoryInfo(path).GetAccessControl(AccessControlSections.Owner | AccessControlSections.Access)
            : new FileInfo(path).GetAccessControl(AccessControlSections.Owner | AccessControlSections.Access);
        EnsureTrustedOwner(path, security);
        var holders = security.GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>()
            .Where(rule => rule.AccessControlType == AccessControlType.Allow
                && !rule.PropagationFlags.HasFlag(PropagationFlags.InheritOnly)
                && ((int)rule.FileSystemRights & mask) != 0)
            .Select(rule => rule.IdentityReference.Value)
            .Where(sid => !_trustedOwners.Contains(sid, StringComparer.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (holders.Count > 0)
        {
            throw new AtriumToolException(
                AtriumExitCode.Error,
                $"'{path}' lets {string.Join(", ", holders)} {what} it; only SYSTEM and Administrators may. Nothing was changed.");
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
