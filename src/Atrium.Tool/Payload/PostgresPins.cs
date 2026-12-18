// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Text.Json;

namespace Atrium.Tool.Payload;

/// <summary>
/// Content of pins/postgres.json: the PostgreSQL major and version and, per Windows runtime identifier, the download, its SHA-256
/// and the folder inside the zip that holds bin, lib and share.
/// </summary>
/// <param name="Pins">Pin per runtime identifier (win-x64, win-arm64).</param>
public sealed record PostgresPins(int Major, string Version, IReadOnlyDictionary<string, PostgresPin> Pins)
{
    private const string MajorProperty = "major";
    private const string VersionProperty = "version";
    private const string UrlProperty = "url";
    private const string Sha256Property = "sha256";
    private const string RootProperty = "root";
    private const string RidPrefix = "win-";

    public static PostgresPins Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var pins = root.EnumerateObject()
            .Where(property => property.Name.StartsWith(RidPrefix, StringComparison.Ordinal))
            .ToDictionary(
                property => property.Name,
                property => new PostgresPin(
                    Required(property.Value, UrlProperty),
                    Required(property.Value, Sha256Property),
                    Required(property.Value, RootProperty)),
                StringComparer.Ordinal);
        return new PostgresPins(root.GetProperty(MajorProperty).GetInt32(), Required(root, VersionProperty), pins);
    }

    public PostgresPin For(string rid) =>
        Pins.TryGetValue(rid, out var pin) ? pin : throw new ArgumentException($"pins/postgres.json has no entry for {rid}.", nameof(rid));

    private static string Required(JsonElement element, string name) =>
        element.GetProperty(name).GetString() ?? throw new JsonException($"'{name}' must be a string.");
}
