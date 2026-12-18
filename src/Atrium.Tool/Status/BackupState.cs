// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Text.Json.Serialization;

namespace Atrium.Tool.Status;

[JsonConverter(typeof(JsonStringEnumConverter<BackupState>))]
public enum BackupState
{
    [JsonStringEnumMemberName("none")]
    None,

    [JsonStringEnumMemberName("ok")]
    Ok,

    [JsonStringEnumMemberName("stale")]
    Stale,
}
