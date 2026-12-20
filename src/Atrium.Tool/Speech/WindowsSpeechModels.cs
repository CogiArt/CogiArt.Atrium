// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Runtime.Versioning;
using Atrium.Tool.Constants;
using Atrium.Tool.Ensure;
using Atrium.Tool.Locking;
using Atrium.Tool.Logging;
using Atrium.Tool.Paths;
using Atrium.Tool.Platform.Windows;
using Atrium.Tool.Ports;
using Atrium.Tool.Registry;
using Microsoft.Extensions.Logging;

namespace Atrium.Tool.Speech;

/// <summary>
/// Builds the real model installer and remover on Windows; they use their own lock (mutex and file) next to the provisioning lock.
/// </summary>
[SupportedOSPlatform("windows")]
public static class WindowsSpeechModels
{
    public static SpeechModelInstaller Installer(AtriumLayout layout, ILoggerFactory factory, SecretRedactor redactor)
    {
        var owner = new PortOwner(ListenerOwnerLookup.ListenerProcessIds, WindowsEnsureComposition.ImagePathOf, layout.ProgramBase);
        return new SpeechModelInstaller(
            layout,
            ModelsLock(layout),
            new WindowsProvisioningLock(WindowsLockProbe.MutexName, layout.LockFile),
            new RegistryStore(layout.Root, factory.CreateLogger<RegistryStore>()),
            new HttpSpeechModelClient(),
            owner.Of,
            redactor,
            factory.CreateLogger<SpeechModelInstaller>());
    }

    public static SpeechModelRemover Remover(AtriumLayout layout, ILoggerFactory factory) => new(
        layout,
        ModelsLock(layout),
        new WindowsProvisioningLock(WindowsLockProbe.MutexName, layout.LockFile),
        new RegistryStore(layout.Root, factory.CreateLogger<RegistryStore>()),
        new WindowsSpeechServiceControl(new WindowsServiceManager()),
        factory.CreateLogger<SpeechModelRemover>());

    private static WindowsProvisioningLock ModelsLock(AtriumLayout layout) =>
        new(AtriumNames.ModelsMutex, layout.ModelsLockFile);
}
