// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;
using Json.Schema;

namespace Atrium.Tool.Tests.Schema;

/// <summary>
/// Loads the schema (once each, the schema registry refuses a second load) and sample files copied next to the test assembly and evaluates JSON against a schema with format checks on.
/// </summary>
internal static class SchemaFiles
{
    internal const string Registry = "atrium.registry.v1.json";
    internal const string BackupIndex = "atrium.backup-index.v1.json";
    internal const string BackupHeader = "backup-header.v1.json";
    internal const string RegistryFull = "registry-full.json";
    internal const string RegistryEmpty = "registry-empty.json";
    internal const string BackupIndexSample = "backup-index.json";
    internal const string BackupHeaderSample = "backup-header.json";

    private const string SchemaFolder = "schema";
    private const string SamplesFolder = "samples";
    private const string SpecFile = "spec/atrium-design.md";

    private static readonly ConcurrentDictionary<string, JsonSchema> Schemas = new(StringComparer.Ordinal);

    internal static string SchemaPath(string name) => Path.Combine(TestContext.CurrentContext.TestDirectory, SchemaFolder, name);

    internal static string SamplePath(string name) =>
        Path.Combine(TestContext.CurrentContext.TestDirectory, SchemaFolder, SamplesFolder, name);

    internal static string SpecText() => File.ReadAllText(Path.Combine(TestContext.CurrentContext.TestDirectory, SpecFile));

    internal static JsonNode Sample(string name) => JsonNode.Parse(File.ReadAllText(SamplePath(name)))!;

    internal static EvaluationResults Evaluate(string schemaName, JsonNode instance)
    {
        var schema = Schemas.GetOrAdd(schemaName, name => JsonSchema.FromText(File.ReadAllText(SchemaPath(name))));
        using var document = JsonDocument.Parse(instance.ToJsonString());
        return schema.Evaluate(document.RootElement, new EvaluationOptions
        {
            RequireFormatValidation = true,
            OutputFormat = OutputFormat.List,
        });
    }
}
