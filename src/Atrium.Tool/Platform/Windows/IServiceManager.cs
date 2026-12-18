// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Tool.Platform.Windows;

public interface IServiceManager
{
    bool Exists(string name);

    void CreateOrUpdate(ServiceSpec spec);

    void Start(string name, TimeSpan timeout);

    void Stop(string name, TimeSpan timeout);

    void Delete(string name);

    int? ProcessId(string name);

    string? BinaryPath(string name);
}
