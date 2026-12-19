// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Ensure;
using Atrium.Tool.Locking;
using Atrium.Tool.Registry;
using Atrium.Tool.Speech;
using Microsoft.Extensions.Logging;

namespace Atrium.Tool.Apps;

/// <summary>
/// <c>atrium models add|remove</c>, first half: changes the speech models an app needs in the registry, under the provisioning lock and
/// nothing else (no download, no delete; the caller does those after the lock is released).
/// </summary>
/// <param name="provisioningLock">Serialises all provisioning on this machine.</param>
/// <param name="store">The registry.</param>
/// <param name="logger">Progress log.</param>
public sealed class ModelNeedsService(IProvisioningLock provisioningLock, IRegistryStore store, ILogger<ModelNeedsService> logger)
{
    public void Add(AppId app, string model) => Change(app, model, add: true);

    public void Remove(AppId app, string model) => Change(app, model, add: false);

    private void Change(AppId app, string model, bool add)
    {
        SpeechModelCatalog.RequireKnown(model);

        using var held = provisioningLock.Acquire(TimeSpan.FromMinutes(AtriumDefaults.LockWaitMinutes));
        var registry = store.Read();
        RegistryGuard.RefuseIfReadFromBackup(store);
        if (registry is null || registry.Removed)
        {
            throw new AtriumToolException(AtriumExitCode.Error, "Atrium is not installed on this computer. Nothing was changed.");
        }

        var entry = registry.Apps.FirstOrDefault(other => string.Equals(other.Id, app.Value, StringComparison.Ordinal))
            ?? throw new AtriumToolException(AtriumExitCode.Error, $"'{app.Value}' is not registered. Nothing was changed.");
        var models = entry.Models.Where(existing => !string.Equals(existing, model, StringComparison.Ordinal)).ToList();
        if (add)
        {
            models.Add(model);
        }

        store.Write(registry with { Apps = registry.Apps.Select(other => other == entry ? entry with { Models = models } : other).ToList() });
        logger.LogInformation("{App} {Change} the speech model {Model}.", app.Value, add ? "now needs" : "no longer needs", model);
    }
}
