// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Registry;

namespace Atrium.Tool.Tests.Docker;

public sealed class FailingRegistryStore(IRegistryStore inner) : IRegistryStore
{
    public bool LastReadFromBackup => inner.LastReadFromBackup;

    public AtriumRegistry? Read() => inner.Read();

    public void Write(AtriumRegistry registry) => throw new IOException("disk full");
}
