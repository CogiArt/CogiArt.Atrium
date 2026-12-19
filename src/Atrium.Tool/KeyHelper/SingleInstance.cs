// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Constants;

namespace Atrium.Tool.KeyHelper;

/// <summary>
/// One key helper window per computer, so a web page cannot open it again and again. A second start finds the mutex taken and ends.
/// </summary>
public sealed class SingleInstance : IDisposable
{
    public const string MutexName = AtriumNames.KeyHelperMutex;

    private readonly Mutex _mutex;

    private SingleInstance(Mutex mutex)
    {
        _mutex = mutex;
    }

    public static SingleInstance? TryAcquire(string name = MutexName)
    {
        Mutex mutex;
        try
        {
            mutex = new Mutex(false, name, out _);
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }

        try
        {
            if (mutex.WaitOne(0))
            {
                return new SingleInstance(mutex);
            }
        }
        catch (AbandonedMutexException)
        {
            return new SingleInstance(mutex);
        }

        mutex.Dispose();
        return null;
    }

    public void Dispose()
    {
        _mutex.ReleaseMutex();
        _mutex.Dispose();
    }
}
