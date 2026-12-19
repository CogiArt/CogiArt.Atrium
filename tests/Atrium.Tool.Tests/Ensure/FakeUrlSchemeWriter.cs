// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Platform.Windows;

namespace Atrium.Tool.Tests.Ensure;

public sealed class FakeUrlSchemeWriter : IUrlSchemeWriter
{
    public string? Registered { get; private set; }

    public int Removed { get; private set; }

    public void Register(string keyHelperPath) => Registered = keyHelperPath;

    public void Remove() => Removed++;
}
