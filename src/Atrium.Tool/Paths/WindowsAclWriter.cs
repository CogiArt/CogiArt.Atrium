// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;

namespace Atrium.Tool.Paths;

/// <summary>
/// Creates a folder with, or resets an existing folder to, exactly the given protected access list (no inherited entries). Refuses
/// (exit 1) a reparse point anywhere in the path and an existing folder owned by an account other than SYSTEM, Administrators,
/// TrustedInstaller or the running account, because a folder pre-created by an ordinary user may hide links or hard links inside.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsAclWriter : IAclWriter
{
    private const InheritanceFlags Inherited = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;

    public void SetExclusive(string path, AclSpec spec)
    {
        PathGuard.EnsureNoReparsePoint(path);
        var security = new DirectorySecurity();
        security.SetAccessRuleProtection(true, false);
        if (spec.OwnerSid is not null)
        {
            security.SetOwner(new SecurityIdentifier(spec.OwnerSid));
        }

        AddRules(security, spec.FullControlSids, FileSystemRights.FullControl);
        AddRules(security, spec.ModifySids, FileSystemRights.Modify);
        AddRules(security, spec.ReadSids, FileSystemRights.ReadAndExecute);

        var directory = new DirectoryInfo(path);
        if (directory.Exists)
        {
            EnsureTrustedOwner(directory);
            directory.SetAccessControl(security);
        }
        else
        {
            directory.Create(security);
        }

        PathGuard.EnsureNoReparsePoint(path);
    }

    private static void AddRules(DirectorySecurity security, IEnumerable<string> sids, FileSystemRights rights)
    {
        foreach (var sid in sids)
        {
            security.AddAccessRule(new FileSystemAccessRule(
                new SecurityIdentifier(sid), rights, Inherited, PropagationFlags.None, AccessControlType.Allow));
        }
    }

    private static void EnsureTrustedOwner(DirectoryInfo directory)
    {
        var owner = directory.GetAccessControl(AccessControlSections.Owner).GetOwner(typeof(SecurityIdentifier))?.Value;
        var trusted = new[] { WellKnownSids.LocalSystem, WellKnownSids.Administrators, WellKnownSids.TrustedInstaller, WindowsIdentity.GetCurrent().User?.Value };
        if (owner is null || !trusted.Contains(owner, StringComparer.OrdinalIgnoreCase))
        {
            throw new AtriumToolException(
                AtriumExitCode.Error,
                $"'{directory.FullName}' already exists and belongs to {owner ?? "nobody"}, not to an administrator; nothing was changed.");
        }
    }
}
