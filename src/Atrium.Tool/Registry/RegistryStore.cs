// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Text;
using System.Text.Json;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Microsoft.Extensions.Logging;

namespace Atrium.Tool.Registry;

/// <summary>
/// Reads and writes atrium.json in one folder. A write goes to atrium.json.partial, is flushed to disk and then replaces atrium.json,
/// keeping the previous file as atrium.json.bak; a read that finds atrium.json unreadable falls back to the .bak with a warning. A
/// registry with a schema version above the one this tool knows is never read into the model nor overwritten (exit 5).
/// Callers hold the provisioning lock.
/// </summary>
/// <param name="directory">Existing folder of the registry, created with its ACL by the Atrium layout.</param>
/// <param name="logger">Receives the fallback warning.</param>
public sealed class RegistryStore(string directory, ILogger<RegistryStore> logger) : IRegistryStore
{
    private const string SchemaVersionProperty = "schemaVersion";
    private static readonly Encoding Utf8WithoutBom = new UTF8Encoding(false);

    private string MainFile => Path.Combine(directory, AtriumNames.RegistryFile);

    private string BakFile => Path.Combine(directory, AtriumNames.RegistryBackupFile);

    private string PartialFile => Path.Combine(directory, AtriumNames.RegistryPartialFile);

    public AtriumRegistry? Read()
    {
        if (!File.Exists(MainFile) && !File.Exists(BakFile))
        {
            return null;
        }

        if (TryRead(MainFile, out var registry, out var mainProblem))
        {
            return registry;
        }

        if (TryRead(BakFile, out registry, out var bakProblem))
        {
            logger.LogWarning("The registry {Main} is unreadable ({Problem}); using {Bak}.", MainFile, mainProblem, BakFile);
            return registry;
        }

        throw new AtriumToolException(
            AtriumExitCode.Error,
            $"Both registry files are unreadable: {MainFile} ({mainProblem}) and {BakFile} ({bakProblem}). Nothing was changed.");
    }

    public void Write(AtriumRegistry registry)
    {
        if (registry.SchemaVersion != AtriumDefaults.RegistrySchemaVersion)
        {
            throw new ArgumentException($"Only registry schema version {AtriumDefaults.RegistrySchemaVersion} can be written.", nameof(registry));
        }

        var onDisk = File.Exists(MainFile) ? SchemaVersionOf(File.ReadAllText(MainFile)) : null;
        RefuseNewer(onDisk, MainFile);

        var bytes = Utf8WithoutBom.GetBytes(RegistryJson.Serialize(registry));
        using (var stream = new FileStream(PartialFile, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            stream.Write(bytes);
            stream.Flush(true);
        }

        if (File.Exists(MainFile))
        {
            File.Replace(PartialFile, MainFile, BakFile);
        }
        else
        {
            File.Move(PartialFile, MainFile);
        }
    }

    private static bool TryRead(string path, out AtriumRegistry? registry, out string problem)
    {
        registry = null;
        if (!File.Exists(path))
        {
            problem = "missing";
            return false;
        }

        var text = File.ReadAllText(path);
        RefuseNewer(SchemaVersionOf(text), path);
        try
        {
            var parsed = RegistryJson.Parse(text);
            if (parsed.SchemaVersion != AtriumDefaults.RegistrySchemaVersion)
            {
                problem = $"unknown schema version {parsed.SchemaVersion}";
                return false;
            }

            registry = parsed;
            problem = string.Empty;
            return true;
        }
        catch (JsonException failure)
        {
            problem = failure.Message;
            return false;
        }
    }

    private static void RefuseNewer(int? schemaVersion, string path)
    {
        if (schemaVersion > AtriumDefaults.RegistrySchemaVersion)
        {
            throw new AtriumToolException(
                AtriumExitCode.NewerAtrium,
                $"{path} has schema version {schemaVersion}; a newer Atrium is installed. Nothing was changed.");
        }
    }

    private static int? SchemaVersionOf(string text)
    {
        try
        {
            using var document = JsonDocument.Parse(text);
            return document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty(SchemaVersionProperty, out var version)
                && version.TryGetInt32(out var value)
                    ? value
                    : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
