// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Backup;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Registry;

namespace Atrium.Tool.KeyHelper;

/// <summary>
/// The rules of the key helper window (spec 8.10, PC2-18). Elevation is checked before anything is read. A key that already exists is
/// only named (fingerprint), never replaced: rotation is the administrator command <c>atrium rotate-recovery-key</c>. The key text goes
/// to the caller once and is never written anywhere by this class.
/// </summary>
/// <param name="isElevated">True when the process runs with administrator rights.</param>
/// <param name="store">The registry (read only here).</param>
/// <param name="keys">Creates the key through the same code as the console command.</param>
public sealed class KeyHelperFlow(Func<bool> isElevated, IRegistryStore store, RecoveryKeyService keys)
{
    public const string RotateCommand = "atrium rotate-recovery-key";

    public KeyHelperView Inspect()
    {
        if (!isElevated())
        {
            return new KeyHelperView(KeyHelperState.NotElevated);
        }

        var registry = store.Read();
        if (registry is null || registry.Removed)
        {
            return new KeyHelperView(KeyHelperState.NotInstalled);
        }

        return registry.Backup.RecoveryKey is { State: RecoveryKeyState.Confirmed } key
            ? new KeyHelperView(KeyHelperState.AlreadyConfirmed, key.Id)
            : new KeyHelperView(KeyHelperState.ReadyToCreate);
    }

    public PendingRecoveryKey Begin()
    {
        if (Inspect().State != KeyHelperState.ReadyToCreate)
        {
            throw new AtriumToolException(AtriumExitCode.Error, "The key helper can only create the first recovery key; nothing was changed.");
        }

        var pending = keys.Begin();
        if (pending.ReplacesKey)
        {
            pending.Dispose();
            throw new AtriumToolException(AtriumExitCode.Error, "A recovery key exists already; the key helper never replaces it. Nothing was changed.");
        }

        return pending;
    }

    public RotationReport Complete(PendingRecoveryKey pending, string typedLastGroup)
    {
        if (pending.ReplacesKey)
        {
            throw new AtriumToolException(AtriumExitCode.Error, "A recovery key exists already; the key helper never replaces it. Nothing was changed.");
        }

        return keys.Complete(pending, typedLastGroup);
    }
}
