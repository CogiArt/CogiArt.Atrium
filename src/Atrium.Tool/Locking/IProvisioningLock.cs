// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Tool.Locking;

public interface IProvisioningLock
{
    IDisposable Acquire(TimeSpan wait);
}
