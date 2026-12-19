// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Locking;
using Atrium.Tool.Paths;
using Atrium.Tool.Platform.Windows;
using Atrium.Tool.Postgres;
using Atrium.Tool.Registry;
using Microsoft.Extensions.Logging;

namespace Atrium.Tool.Ensure;

/// <summary>
/// Removes Atrium from this computer (spec §8.7): refused with exit 4 while apps are registered; otherwise stops and deletes the
/// services, the "Installed apps" entry and the program files and marks the registry <c>removed</c>, keeping the cluster, backups,
/// speech models, admin folder and registry, so a later ensure re-uses them. With delete-data it also deletes those, but only for a
/// registry, only when every cluster folder's marker carries this installation's id and no retained database of an uninstalled app is
/// left. The order keeps a broken run repeatable: data first, then the "Installed apps" entry and the program files, the registry last
/// (with data kept: the registry is marked before the entry and the program files go). The log folder and the lock file stay.
/// </summary>
/// <param name="layout">Folders of this installation.</param>
/// <param name="provisioningLock">Serialises all provisioning on this machine.</param>
/// <param name="store">The registry.</param>
/// <param name="services">Stops and deletes the Atrium services.</param>
/// <param name="arp">Deletes the "Installed apps" entry.</param>
/// <param name="tasks">Deletes the nightly backup task.</param>
/// <param name="urlScheme">Removes the atrium-keyhelper: URL scheme.</param>
/// <param name="programFiles">Deletes the program files.</param>
/// <param name="acl">Takes the service account's access off the cluster before it is deleted.</param>
/// <param name="output">Standard output for the one-line result.</param>
/// <param name="logger">Progress log.</param>
public sealed class RemoveService(
    AtriumLayout layout,
    IProvisioningLock provisioningLock,
    IRegistryStore store,
    IServiceManager services,
    IArpEntryWriter arp,
    ITaskScheduler tasks,
    IUrlSchemeWriter urlScheme,
    IProgramFilesRemover programFiles,
    IAclWriter acl,
    TextWriter output,
    ILogger<RemoveService> logger)
{
    private static readonly TimeSpan ServiceTimeout = TimeSpan.FromMinutes(AtriumDefaults.ServiceTimeoutMinutes);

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

        RemoveLockHeld(registry, deleteData);
    }

    internal void RemoveLockHeld(AtriumRegistry? registry, bool deleteData)
    {
        if (deleteData)
        {
            CheckDataMayBeDeleted(registry);
        }

        foreach (var name in new[] { AtriumNames.SpeechService, AtriumNames.PostgresService }.Where(services.Exists))
        {
            services.Stop(name, ServiceTimeout);
            services.Delete(name);
        }

        if (deleteData)
        {
            DeleteDataFolders();
        }
        else if (registry is not null)
        {
            store.Write(registry with { Apps = [], Removed = true });
        }

        tasks.RemoveNightlyBackup();
        urlScheme.Remove();
        arp.Delete();
        programFiles.Remove(layout.ProgramBase);
        if (deleteData)
        {
            DeleteRegistry();
        }

        output.WriteLine(deleteData ? "removed Atrium and its data" : "removed Atrium; data kept");
        logger.LogInformation("Atrium removed; data {Data}.", deleteData ? "deleted" : "kept");
    }

    private void CheckDataMayBeDeleted(AtriumRegistry? registry)
    {
        if (registry is { Retained.Count: > 0 })
        {
            throw new AtriumToolException(
                AtriumExitCode.Error,
                $"Kept databases of uninstalled apps remain ({string.Join(", ", registry.Retained.Select(entry => entry.Database))}); delete them with "
                + "atrium unregister-app --app <id> --delete-data first (after atrium ensure if Atrium was removed). Nothing was changed.");
        }

        if (registry is null)
        {
            throw new AtriumToolException(AtriumExitCode.Error, "No registry of this installation was found, so no data is deleted. Nothing was changed.");
        }

        if (Directory.Exists(layout.PgDataRoot))
        {
            PathGuard.EnsureNoReparsePoint(layout.PgDataRoot);
            foreach (var cluster in Directory.EnumerateDirectories(layout.PgDataRoot))
            {
                PathGuard.EnsureNoReparsePoint(cluster);
                ClusterMarker.CheckOwnership(cluster, registry.InstallId);
            }
        }
    }

    private void DeleteDataFolders()
    {
        if (Directory.Exists(layout.PgDataRoot))
        {
            foreach (var cluster in Directory.EnumerateDirectories(layout.PgDataRoot))
            {
                PathGuard.EnsureNoReparsePoint(cluster);
                acl.SetExclusive(cluster, WindowsAtriumLayout.AdminAcl);
            }
        }

        foreach (var folder in new[] { layout.PgDataRoot, layout.BackupsRoot, layout.SttModels, layout.Speech, layout.Admin }.Where(Directory.Exists))
        {
            ReparseSafeTree.Delete(folder);
        }
    }

    private void DeleteRegistry()
    {
        foreach (var file in new[] { layout.RegistryFile, Path.Combine(layout.Root, AtriumNames.RegistryBackupFile) }.Where(File.Exists))
        {
            PathGuard.EnsureNoReparsePoint(file);
            File.Delete(file);
        }
    }
}
