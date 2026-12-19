// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Ensure;

namespace Atrium.Tool.Tests.Ensure;

public sealed class RecordingProgramFilesRemover : IProgramFilesRemover
{
    public List<string> Removed { get; } = [];

    public void Remove(string programBase) => Removed.Add(programBase);
}
