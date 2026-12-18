// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Tool.Locking;

/// <summary>
/// Owns a named mutex on its own thread (mutex ownership is per thread) and releases it there when disposed.
/// </summary>
/// <param name="name">Name of the mutex.</param>
internal sealed class MutexHolder(string name) : IDisposable
{
    private readonly ManualResetEventSlim _release = new(false);
    private readonly TaskCompletionSource<bool> _acquired = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Thread? _thread;
    private int _disposed;

    internal bool Acquire(TimeSpan wait)
    {
        _thread = new Thread(() => Hold(wait)) { IsBackground = true, Name = name };
        _thread.Start();
        try
        {
            var acquired = _acquired.Task.GetAwaiter().GetResult();
            if (!acquired)
            {
                _thread.Join();
            }

            return acquired;
        }
        catch
        {
            _thread.Join();
            throw;
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1)
        {
            return;
        }

        _release.Set();
        _thread?.Join();
        _release.Dispose();
    }

    private void Hold(TimeSpan wait)
    {
        Mutex mutex;
        bool owned;
        try
        {
            mutex = new Mutex(false, name);
        }
        catch (Exception failure)
        {
            _acquired.SetException(failure);
            return;
        }

        using var owner = mutex;
        try
        {
            owned = mutex.WaitOne(wait);
        }
        catch (AbandonedMutexException)
        {
            owned = true;
        }
        catch (Exception failure)
        {
            _acquired.SetException(failure);
            return;
        }

        _acquired.SetResult(owned);
        if (!owned)
        {
            return;
        }

        _release.Wait();
        mutex.ReleaseMutex();
    }
}
