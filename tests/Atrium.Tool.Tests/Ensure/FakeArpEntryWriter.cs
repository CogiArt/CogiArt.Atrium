// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Legacy;
using Atrium.Tool.Platform.Windows;
using Atrium.Tool.Postgres;

namespace Atrium.Tool.Tests.Ensure;

public sealed class FakeArpEntryWriter : IArpEntryWriter
{
    public ArpEntry? Entry { get; private set; }

    public bool Deleted { get; private set; }

    public void Write(ArpEntry entry) => Entry = entry;

    public void Delete()
    {
        Entry = null;
        Deleted = true;
    }
}
