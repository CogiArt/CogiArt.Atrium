// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Tool.Locking;

/// <summary>
/// Provisioning lock on Windows: the named mutex and, inside it, the exclusive lock file, both within one wait. The mutex is owned
/// by a dedicated thread, so the returned handle can be disposed from any thread (after an await); an abandoned mutex counts as
/// acquired because its holder died.
/// </summary>
/// <param name="mutexName">Mutex name, Global\Atrium.Provisioning in production; tests pass a unique name.</param>
/// <param name="lockFilePath">Lock file below the Atrium data root.</param>
public sealed class WindowsProvisioningLock(string mutexName, string lockFilePath) : IProvisioningLock
{
    public IDisposable Acquire(TimeSpan wait)
    {
        LockFileHandle.Validate(wait);
        var deadline = DateTime.UtcNow + wait;
        var holder = new MutexHolder(mutexName);
        if (!holder.Acquire(wait))
        {
            throw LockFileHandle.Timeout(mutexName, wait);
        }

        try
        {
            var remaining = deadline - DateTime.UtcNow;
            return new Held(holder, LockFileHandle.Open(lockFilePath, deadline, remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero));
        }
        catch
        {
            holder.Dispose();
            throw;
        }
    }

    private sealed class Held(MutexHolder holder, FileStream file) : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 1)
            {
                return;
            }

            file.Dispose();
            holder.Dispose();
        }
    }
}
