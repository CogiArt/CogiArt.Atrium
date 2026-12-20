// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Locking;
using Atrium.Tool.Paths;
using Atrium.Tool.Postgres;
using Atrium.Tool.Processes;
using Atrium.Tool.Registry;
using Microsoft.Extensions.Logging;

namespace Atrium.Tool.Platform.Linux;

/// <summary>
/// Removes Atrium from a Debian/Ubuntu computer: refused with exit 4 while apps are registered; otherwise stops and deletes the Atrium
/// units and marks the registry <c>removed</c>, keeping the cluster, backups, models and registry, so a later ensure re-uses them. With
/// delete-data it also drops the Atrium cluster (only when its marker carries this installation's id and no retained database is left),
/// deletes the Atrium folders and the speech user. The distribution's own clusters are never touched.
/// </summary>
/// <param name="layout">Folders of this installation.</param>
/// <param name="provisioningLock">Serialises provisioning runs.</param>
/// <param name="store">The registry.</param>
/// <param name="systemd">Stops and removes the units.</param>
/// <param name="runner">Runs pg_dropcluster and userdel.</param>
/// <param name="output">Standard output for the one-line result.</param>
/// <param name="logger">Progress log.</param>
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class LinuxRemoveService(
    AtriumLayout layout,
    IProvisioningLock provisioningLock,
    IRegistryStore store,
    ISystemd systemd,
    IProcessRunner runner,
    TextWriter output,
    ILogger<LinuxRemoveService> logger)
{
    private static readonly TimeSpan CommandTimeout = TimeSpan.FromMinutes(2);
    private static readonly string[] Units =
    [
        AtriumNames.BackupTimer,
        AtriumNames.BackupService,
        LinuxSpeechProvisioner.UnitName,
        AtriumNames.PostgresUnitName,
    ];

    public void Run(bool deleteData)
    {
        using var held = provisioningLock.Acquire(TimeSpan.FromMinutes(AtriumDefaults.LockWaitMinutes));
        var registry = store.Read();
        RegistryGuard.RefuseIfReadFromBackup(store);
        if (registry is { Removed: false, Apps.Count: > 0 })
        {
            throw new AtriumToolException(
                AtriumExitCode.AppsRegistered,
                $"Atrium is still used by {string.Join(", ", registry.Apps.Select(app => app.Id))}; uninstall these apps first. Nothing was changed.");
        }

        if (deleteData)
        {
            CheckDataMayBeDeleted(registry);
        }

        foreach (var unit in Units.Where(systemd.UnitExists))
        {
            if (systemd.IsActive(unit))
            {
                systemd.Stop(unit);
            }

            systemd.RemoveUnit(unit);
        }

        if (deleteData)
        {
            DeleteData();
        }
        else if (registry is not null)
        {
            store.Write(registry with { Apps = [], Removed = true });
        }

        output.WriteLine(deleteData ? "removed Atrium and its data" : "removed Atrium; data kept");
        logger.LogInformation("Atrium removed; data {Data}.", deleteData ? "deleted" : "kept");
    }

    private void CheckDataMayBeDeleted(AtriumRegistry? registry)
    {
        if (registry is null)
        {
            throw new AtriumToolException(AtriumExitCode.Error, "No registry of this installation was found, so no data is deleted. Nothing was changed.");
        }

        if (registry.Retained.Count > 0)
        {
            throw new AtriumToolException(
                AtriumExitCode.Error,
                $"Kept databases of uninstalled apps remain ({string.Join(", ", registry.Retained.Select(entry => entry.Database))}); delete them with "
                + "atrium unregister-app --app <id> --delete-data first. Nothing was changed.");
        }

        var cluster = layout.PgData(AtriumDefaults.PostgresMajor);
        if (Directory.Exists(cluster))
        {
            PathGuard.EnsureNoReparsePoint(cluster);
            ClusterMarker.CheckOwnership(cluster, registry.InstallId);
        }
    }

    private void DeleteData()
    {
        if (Directory.Exists(layout.PgData(AtriumDefaults.PostgresMajor)))
        {
            runner.Run("pg_dropcluster", ["--stop", AtriumDefaults.PostgresMajor.ToString(System.Globalization.CultureInfo.InvariantCulture), AtriumNames.LinuxClusterName], CommandTimeout);
        }

        TryUserDelete();
        foreach (var folder in new[] { layout.Root, layout.BackupsRoot, layout.Speech, layout.SttModels })
        {
            if (Directory.Exists(folder))
            {
                ReparseSafeTree.Delete(folder);
            }
        }
    }

    private void TryUserDelete()
    {
        try
        {
            runner.Run("userdel", [AtriumNames.SpeechUser], CommandTimeout);
        }
        catch (AtriumToolException)
        {
            logger.LogDebug("The speech user did not exist.");
        }
    }
}
