// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Constants;
using Atrium.Tool.Ensure;
using Atrium.Tool.Locking;
using Atrium.Tool.Paths;
using Atrium.Tool.Platform.Windows;
using Atrium.Tool.Registry;
using Microsoft.Extensions.Logging;

namespace Atrium.Tool.Speech;

/// <summary>
/// Deletes the folders of speech models that this command's caller just stopped needing. The speech service has no delete call, so
/// Atrium does it: models lock first, then the provisioning lock (so ensure cannot move the program folder meanwhile), the registry
/// read again (a model some app needs is kept), the service stopped around the delete, started again afterwards. Only models named by the
/// caller are candidates, never a sweep of the folder; paths come from the catalog and the tree is deleted without following a link (the service is stopped first, so its account cannot change the tree meanwhile).
/// </summary>
/// <param name="layout">Folders of this installation.</param>
/// <param name="modelsLock">Serialises model downloads and deletions on this machine.</param>
/// <param name="provisioningLock">Serialises all provisioning on this machine.</param>
/// <param name="store">The registry.</param>
/// <param name="services">Windows services.</param>
/// <param name="logger">Progress log.</param>
public sealed class SpeechModelRemover(
    AtriumLayout layout,
    IProvisioningLock modelsLock,
    IProvisioningLock provisioningLock,
    IRegistryStore store,
    IServiceManager services,
    ILogger logger)
{
    private static readonly TimeSpan ServiceTimeout = TimeSpan.FromMinutes(AtriumDefaults.ServiceTimeoutMinutes);

    public void RemoveUnneeded(IReadOnlyList<string> candidates)
    {
        using var heldModels = modelsLock.Acquire(TimeSpan.FromMinutes(AtriumDefaults.ModelsLockWaitMinutes));
        using var held = provisioningLock.Acquire(TimeSpan.FromMinutes(AtriumDefaults.LockWaitMinutes));
        var registry = store.Read();
        RegistryGuard.RefuseIfReadFromBackup(store);
        if (registry is null || registry.Removed)
        {
            return;
        }

        var stale = candidates
            .Where(model => SpeechModelCatalog.IsKnown(model) && !registry.Apps.Any(app => app.Models.Contains(model, StringComparer.Ordinal)))
            .SelectMany(model => SpeechModelCatalog.Folders(model))
            .Select(folder => Path.Combine(layout.SttModels, folder))
            .Where(Directory.Exists)
            .ToList();
        if (stale.Count == 0)
        {
            return;
        }

        var running = services.Exists(AtriumNames.SpeechService);
        var deleted = false;
        try
        {
            if (running)
            {
                services.Stop(AtriumNames.SpeechService, ServiceTimeout);
            }

            foreach (var folder in stale)
            {
                ReparseSafeTree.Delete(folder);
                logger.LogInformation("Deleted the speech model folder {Folder}.", Path.GetFileName(folder));
            }

            deleted = true;
        }
        finally
        {
            if (running)
            {
                RestartService(deleted);
            }
        }
    }

    private void RestartService(bool deleteSucceeded)
    {
        try
        {
            services.Start(AtriumNames.SpeechService, ServiceTimeout);
        }
        catch (Exception failure) when (!deleteSucceeded)
        {
            logger.LogError(failure, "{Service} did not start again after a failed delete.", AtriumNames.SpeechService);
        }
    }
}
