// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Runtime.Versioning;
using Atrium.Tool.Backup;
using Atrium.Tool.Constants;
using Atrium.Tool.KeyHelper;
using Atrium.Tool.Locking;
using Atrium.Tool.Logging;
using Atrium.Tool.Paths;
using Atrium.Tool.Platform.Windows;
using Atrium.Tool.Registry;
using Microsoft.Extensions.Logging;

namespace Atrium.Tool.Apps;

/// <summary>
/// Builds the key helper's flow for the real computer. The log goes to the log folder only (fingerprint, never the key); the key text is
/// registered with the redactor before it can reach any log.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsKeyHelperComposition : IDisposable
{
    private readonly AtriumLog _log;

    public WindowsKeyHelperComposition()
    {
        var layout = WindowsLayoutResolver.Current();
        var redactor = new SecretRedactor();
        _log = new AtriumLog(redactor, [new FileLogSink(layout.Logs)], TimeProvider.System);
        var factory = new AtriumLoggerFactory(_log);
        var store = new RegistryStore(layout.Root, factory.CreateLogger<RegistryStore>());
        var service = new RecoveryKeyService(
            layout,
            new WindowsProvisioningLock(WindowsLockProbe.MutexName, layout.LockFile),
            new WindowsProvisioningLock(AtriumNames.BackupMutex, layout.BackupLockFile),
            store,
            new MachineKeyStore(layout, new DpapiMachineProtector(), new WindowsAclWriter()),
            redactor,
            factory.CreateLogger<RecoveryKeyService>());
        Flow = new KeyHelperFlow(Elevation.IsElevated, store, service);
    }

    public KeyHelperFlow Flow { get; }

    public void Dispose() => _log.Dispose();
}
