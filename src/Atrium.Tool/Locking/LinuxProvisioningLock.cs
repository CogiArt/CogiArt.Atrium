// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Tool.Locking;

/// <summary>
/// Provisioning lock on Linux and in Docker: an exclusive lock on one file (/run/atrium.lock, in a folder only root can write, or a file in the Docker admin volume).
/// </summary>
/// <param name="lockFilePath">Lock file; created if missing.</param>
public sealed class LinuxProvisioningLock(string lockFilePath) : IProvisioningLock
{
    public IDisposable Acquire(TimeSpan wait)
    {
        LockFileHandle.Validate(wait);
        return LockFileHandle.Open(lockFilePath, DateTime.UtcNow + wait, wait);
    }
}
