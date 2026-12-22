// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Tool.Platform.Docker;

public interface IUnixPermissions
{
    UnixOwnership Read(string path);

    void SetOwner(string path, UnixAccount account);

    void SetMode(string path, UnixFileMode mode);
}
