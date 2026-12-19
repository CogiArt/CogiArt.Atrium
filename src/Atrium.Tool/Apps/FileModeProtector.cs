// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Tool.Apps;

/// <summary>
/// Linux protection of app keys at rest: the bytes are stored as they are, protected only by the admin folder (0700 root) and the
/// file mode 0600, as Linux has no machine-bound key store comparable to DPAPI.
/// </summary>
public sealed class FileModeProtector : IKeyProtector
{
    public byte[] Protect(byte[] plain) => plain;

    public byte[] Unprotect(byte[] protectedBytes) => protectedBytes;
}
