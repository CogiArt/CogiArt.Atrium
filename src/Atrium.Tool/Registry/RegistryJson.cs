// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Atrium.Tool.Registry;

/// <summary>
/// Source-generated System.Text.Json context of the registry: camelCase, indented, enums as their schema strings, absent optional
/// values omitted (instance and stt are always written), required constructor parameters and nullability enforced on read.
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    WriteIndented = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    UseStringEnumConverter = true,
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow)]
[JsonSerializable(typeof(AtriumRegistry))]
public sealed partial class RegistryJson : JsonSerializerContext
{
    public static AtriumRegistry Parse(string json) =>
        JsonSerializer.Deserialize(json, Default.AtriumRegistry) ?? throw new JsonException("The registry is the JSON value null.");

    public static string Serialize(AtriumRegistry registry) => JsonSerializer.Serialize(registry, Default.AtriumRegistry);
}
