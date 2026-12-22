// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Tool.Platform.Docker;

public interface IMountTable
{
    bool IsMountPoint(string path);
}
