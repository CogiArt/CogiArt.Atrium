// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Apps;

namespace Atrium.Tool.Tests.Apps;

public sealed class XorProtector : IKeyProtector
{
    private const byte Mask = 0x5A;

    public static byte[] Apply(byte[] data) => data.Select(value => (byte)(value ^ Mask)).ToArray();

    public Action? OnProtect { get; set; }

    public byte[] Protect(byte[] plain)
    {
        OnProtect?.Invoke();
        return Apply(plain);
    }

    public byte[] Unprotect(byte[] protectedBytes) => Apply(protectedBytes);
}
