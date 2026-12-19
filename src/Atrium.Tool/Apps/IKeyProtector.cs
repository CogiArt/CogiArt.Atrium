// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Tool.Apps;

public interface IKeyProtector
{
    byte[] Protect(byte[] plain);

    byte[] Unprotect(byte[] protectedBytes);
}
