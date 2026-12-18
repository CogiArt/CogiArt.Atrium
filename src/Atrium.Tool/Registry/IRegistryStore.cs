// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Tool.Registry;

public interface IRegistryStore
{
    bool LastReadFromBackup { get; }

    AtriumRegistry? Read();

    void Write(AtriumRegistry registry);
}
