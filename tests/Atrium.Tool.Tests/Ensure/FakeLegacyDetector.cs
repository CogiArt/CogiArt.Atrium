// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Legacy;
using Atrium.Tool.Platform.Windows;
using Atrium.Tool.Postgres;

namespace Atrium.Tool.Tests.Ensure;

public sealed class FakeLegacyDetector(bool present) : ILegacyAuditusDetector
{
    public int Calls { get; private set; }

    public bool IsPresent()
    {
        Calls++;
        return present;
    }
}
