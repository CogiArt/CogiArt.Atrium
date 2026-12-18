// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Text.Json.Serialization;

namespace Atrium.Tool.Registry;

public enum RecoveryKeyState
{
    [JsonStringEnumMemberName("missing")]
    Missing,

    [JsonStringEnumMemberName("confirmed")]
    Confirmed,
}
