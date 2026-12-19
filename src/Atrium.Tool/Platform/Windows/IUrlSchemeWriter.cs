// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Tool.Platform.Windows;

public interface IUrlSchemeWriter
{
    void Register(string keyHelperPath);

    void Remove();
}
