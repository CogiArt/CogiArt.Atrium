// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Paths;
using Atrium.Tool.Ensure;
using Atrium.Tool.Locking;
using Atrium.Tool.Registry;
using Microsoft.Extensions.Logging;

namespace Atrium.Tool.Backup;

/// <summary>
/// <c>atrium backup-target</c>: sets or clears the second backup target, a folder on another disk or a network share that receives a
/// copy of every finished backup. A new target is tested first (the folder is created if needed, a probe file is written and deleted);
/// when that fails nothing is changed.
/// </summary>
/// <param name="provisioningLock">Serialises registry changes.</param>
/// <param name="store">The registry.</param>
/// <param name="logger">Progress log.</param>
public sealed class BackupTargetService(IProvisioningLock provisioningLock, IRegistryStore store, ILogger<BackupTargetService> logger)
{
    private const string ProbePrefix = ".atrium-probe-";

    public void Set(string? target)
    {
        if (target is not null)
        {
            Probe(target);
        }

        using var held = provisioningLock.Acquire(TimeSpan.FromMinutes(AtriumDefaults.LockWaitMinutes));
        var registry = store.Read();
        RegistryGuard.RefuseIfReadFromBackup(store);
        if (registry is null || registry.Removed)
        {
            throw new AtriumToolException(AtriumExitCode.Error, "Atrium is not installed on this computer. Nothing was changed.");
        }

        store.Write(registry with { Backup = registry.Backup with { SecondTargetDir = target, LastSecondCopy = null } });
        logger.LogInformation("Second backup target {Action}.", target is null ? "cleared" : "set");
    }

    private static void Probe(string target)
    {
        if (!SecondTargetPath.IsAcceptable(target))
        {
            throw new AtriumToolException(AtriumExitCode.Usage, $"'{target}' is not a folder on a drive or a network share (\\\\server\\share\\folder). Nothing was changed.");
        }

        var probe = Path.Combine(target, ProbePrefix + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(target);
            PrivateFile.CreateNew(probe).Dispose();
            File.Delete(probe);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            throw new AtriumToolException(AtriumExitCode.Error, $"'{target}' cannot be written by the Atrium tool ({ToolText.Clean(failure.Message)}). Nothing was changed.");
        }
    }
}
