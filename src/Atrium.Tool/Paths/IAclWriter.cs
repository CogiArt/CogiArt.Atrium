// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Tool.Paths;

public interface IAclWriter
{
    void SetExclusive(string path, AclSpec spec);

    void SetExclusiveFile(string path, AclSpec spec);
}
