// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Text.Json;

namespace Atrium.Tool.Payload;

/// <summary>
/// Content of payload.json at the root of a payload folder: Atrium version, runtime identifier, the PostgreSQL build and every file
/// of the payload with its SHA-256 (paths relative, with forward slashes).
/// </summary>
/// <param name="Stt">Bundled speech service; absent until P3.</param>
public sealed record PayloadManifest(
    string AtriumVersion,
    string Rid,
    PayloadPostgres Postgres,
    IReadOnlyList<PayloadFile> Files,
    PayloadStt? Stt = null)
{
    public const string FileName = "payload.json";

    public static PayloadManifest Parse(string json) =>
        JsonSerializer.Deserialize(json, PayloadJson.Default.PayloadManifest) ?? throw new JsonException("payload.json is the JSON value null.");
}
