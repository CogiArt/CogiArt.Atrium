// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Cli;
using Atrium.Tool.Constants;

namespace Atrium.Tool.Platform.Docker;

/// <summary>
/// The commands of the Docker image: only <c>ensure</c> and <c>register-app</c> have a Docker implementation; every other command
/// would run Linux code written for a host installation, so it is refused as a usage error before it does anything.
/// </summary>
public static class DockerCommands
{
    public static AtriumCommands Restrict(AtriumCommands commands) => commands with
    {
        Status = _ => Refuse("status"),
        UnregisterApp = (_, _) => Refuse("unregister-app"),
        Remove = _ => Refuse("remove"),
        Models = _ => Refuse("models"),
        Backup = _ => Refuse("backup"),
        Restore = _ => Refuse("restore"),
        RotateRecoveryKey = () => Refuse("rotate-recovery-key"),
        BackupTarget = _ => Refuse("backup-target"),
        DevProvision = commands.DevProvision is null ? null : _ => Refuse("dev-provision"),
        LockProbe = commands.LockProbe is null ? null : (_, _) => Refuse("dev-lock-probe"),
    };

    private static int Refuse(string command) =>
        throw new AtriumToolException(AtriumExitCode.Usage, $"{command} is not supported in the Docker flavour yet. Nothing was changed.");
}
