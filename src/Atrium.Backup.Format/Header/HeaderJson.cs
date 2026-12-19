// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Text.Json;

namespace Atrium.Backup.Format.Header;

/// <summary>
/// JSON form of <see cref="BackupHeader"/> (camelCase). A header that does not parse is an invalid file, never a crash.
/// </summary>
public static class HeaderJson
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { WriteIndented = false };

    public static byte[] Serialize(BackupHeader header) => JsonSerializer.SerializeToUtf8Bytes(header, Options);

    public static BackupHeader Parse(ReadOnlySpan<byte> json)
    {
        try
        {
            return JsonSerializer.Deserialize<BackupHeader>(json, Options) ?? throw new InvalidDataException("The backup header is empty.");
        }
        catch (JsonException failure)
        {
            throw new InvalidDataException("The backup header is not valid.", failure);
        }
    }
}
