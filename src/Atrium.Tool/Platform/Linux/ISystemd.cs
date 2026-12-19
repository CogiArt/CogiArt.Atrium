// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Tool.Platform.Linux;

public interface ISystemd
{
    bool UnitExists(string unit);

    void WriteUnit(string unit, string content);

    void Enable(string unit);

    void Start(string unit);

    void Stop(string unit);

    bool IsActive(string unit);

    void RemoveUnit(string unit);
}
