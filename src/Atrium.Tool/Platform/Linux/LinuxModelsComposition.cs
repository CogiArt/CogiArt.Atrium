// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Runtime.Versioning;
using Atrium.Tool.Apps;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Locking;
using Atrium.Tool.Logging;
using Atrium.Tool.Registry;
using Atrium.Tool.Speech;
using Microsoft.Extensions.Logging;

namespace Atrium.Tool.Platform.Linux;

/// <summary>
/// Runs <c>atrium models</c> on Debian/Ubuntu as root: records the need in the registry and installs or removes the model through
/// the speech service.
/// </summary>
[UnsupportedOSPlatform("windows")]
public static class LinuxModelsComposition
{
    public static int Run(ModelsOptions options, SecretRedactor redactor, TextWriter error)
    {
        using var host = LinuxHost.Open("atrium models", redactor, error);
        var layout = host.Layout;
        var registry = new RegistryStore(layout.Root, host.Factory.CreateLogger<RegistryStore>());
        var needs = new ModelNeedsService(new LinuxProvisioningLock(layout.LockFile), registry, host.Factory.CreateLogger<ModelNeedsService>());
        if (options.Add)
        {
            needs.Add(options.App, options.Model);
            if (!options.NoDownload)
            {
                Installer(host, registry).EnsureInstalledAsync([options.Model], CancellationToken.None).GetAwaiter().GetResult();
            }
        }
        else
        {
            needs.Remove(options.App, options.Model);
            new SpeechModelRemover(
                layout,
                new LinuxProvisioningLock(layout.ModelsLockFile),
                new LinuxProvisioningLock(layout.LockFile),
                registry,
                new SystemdSpeechServiceControl(host.Systemd),
                host.Factory.CreateLogger<SpeechModelRemover>()).RemoveUnneeded([options.Model]);
        }

        return (int)AtriumExitCode.Ok;
    }

    public static SpeechModelInstaller Installer(LinuxHost host, RegistryStore registry) => new(
        host.Layout,
        new LinuxProvisioningLock(host.Layout.ModelsLockFile),
        new LinuxProvisioningLock(host.Layout.LockFile),
        registry,
        new HttpSpeechModelClient(),
        new LinuxPortOwner(host.Runner).Of,
        host.Redactor,
        host.Factory.CreateLogger<SpeechModelInstaller>());
}
