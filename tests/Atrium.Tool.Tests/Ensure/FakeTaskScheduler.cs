// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Platform.Windows;

namespace Atrium.Tool.Tests.Ensure;

public sealed class FakeTaskScheduler : ITaskScheduler
{
    public string? NightlyTool { get; private set; }

    public int Removed { get; private set; }

    public void EnsureNightlyBackup(string toolPath) => NightlyTool = toolPath;

    public void RemoveNightlyBackup() => Removed++;
}
