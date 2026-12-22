// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Cli;
using Atrium.Tool.Constants;

namespace Atrium.Tool.Platform.Docker;

/// <summary>
/// The commands of the Docker image: only <c>ensure</c>, <c>register-app</c> and <c>unregister-app</c> have a Docker implementation;
/// every other command would run Linux code written for a host installation, so it is refused as a usage error before it does
/// anything. So is <c>unregister-app --delete-data</c>: deleting needs a last backup, and there is no backup job yet.
/// </summary>
public static class DockerCommands
{
    public static AtriumCommands Restrict(AtriumCommands commands) => commands with
    {
        Status = _ => Refuse("status"),
        UnregisterApp = commands.UnregisterApp is { } unregister
            ? (app, deleteData) => deleteData ? RefuseDeleteData() : unregister(app, deleteData)
            : null,
        Remove = _ => Refuse("remove"),
        Models = _ => Refuse("models"),
        Backup = _ => Refuse("backup"),
        Restore = _ => Refuse("restore"),
        RotateRecoveryKey = () => Refuse("rotate-recovery-key"),
        BackupTarget = _ => Refuse("backup-target"),
        DevProvision = commands.DevProvision is null ? null : _ => Refuse("dev-provision"),
        LockProbe = commands.LockProbe is null ? null : (_, _) => Refuse("dev-lock-probe"),
    };

    private static int RefuseDeleteData() =>
        throw new AtriumToolException(
            AtriumExitCode.Usage,
            "unregister-app --delete-data is not supported in the Docker flavour yet: it needs the backup job, which does not exist yet. Nothing was changed.");

    private static int Refuse(string command) =>
        throw new AtriumToolException(AtriumExitCode.Usage, $"{command} is not supported in the Docker flavour yet. Nothing was changed.");
}
