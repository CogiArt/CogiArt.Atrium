// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Locking;

namespace Atrium.Tool.Tests.Support;

public sealed class RecordingLock(string path) : IProvisioningLock
{
    private readonly LinuxProvisioningLock _inner = new(path);

    public bool IsHeld { get; private set; }

    public IDisposable Acquire(TimeSpan wait)
    {
        var handle = _inner.Acquire(wait);
        IsHeld = true;
        return new Release(this, handle);
    }

    private sealed class Release(RecordingLock owner, IDisposable handle) : IDisposable
    {
        public void Dispose()
        {
            owner.IsHeld = false;
            handle.Dispose();
        }
    }
}
