// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Globalization;
using System.Text;
using System.Text.Json;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Paths;
using Microsoft.Extensions.Logging;

namespace Atrium.Tool.Registry;

/// <summary>
/// Reads and writes atrium.json in one folder. A write goes to a fresh atrium.json.partial, is flushed to disk and then replaces
/// atrium.json, keeping the previous file as atrium.json.bak; an unreadable atrium.json is moved aside (atrium.json.corrupt-&lt;utc&gt;)
/// instead, so the good .bak survives. A read that finds atrium.json unreadable or invalid falls back to the .bak with a warning and
/// sets <see cref="LastReadFromBackup"/> (the backup may lack the last change, so callers refuse reference-count decisions then).
/// A schema version above the one this tool knows, in atrium.json or the .bak, is never read nor overwritten (exit 5). No file is
/// read or written through a junction or symbolic link. Callers hold the provisioning lock. On Unix apps can open these files and
/// lock them, so the store reads through <see cref="UnlockedFile"/> and never needs a lock on them.
/// </summary>
/// <param name="directory">Existing folder of the registry, created with its ACL by the Atrium layout.</param>
/// <param name="logger">Receives the fallback warning.</param>
/// <param name="afterWrite">Called with the path of atrium.json after each write, e.g. to set its access list.</param>
public sealed class RegistryStore(string directory, ILogger<RegistryStore> logger, Action<string>? afterWrite = null) : IRegistryStore
{
    private const string SchemaVersionProperty = "schemaVersion";
    private const string CorruptSuffix = ".corrupt-";
    private const string CorruptTimeFormat = "yyyyMMddHHmmssfff";
    private const int ReplaceAttempts = 5;
    private const UnixFileMode PublishedMode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead;
    private static readonly TimeSpan ReplaceRetryDelay = TimeSpan.FromMilliseconds(200);
    private static readonly Encoding Utf8WithoutBom = new UTF8Encoding(false);

    private string MainFile => Path.Combine(directory, AtriumNames.RegistryFile);

    private string BakFile => Path.Combine(directory, AtriumNames.RegistryBackupFile);

    private string PartialFile => Path.Combine(directory, AtriumNames.RegistryPartialFile);

    public bool LastReadFromBackup { get; private set; }

    public AtriumRegistry? Read()
    {
        GuardPaths();
        LastReadFromBackup = false;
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
            LastReadFromBackup = true;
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

        GuardPaths();
        RefuseNewer(SchemaVersionOf(MainFile), MainFile);
        RefuseNewer(SchemaVersionOf(BakFile), BakFile);
        var mainIsGood = TryRead(MainFile, out _, out _);

        if (File.Exists(PartialFile))
        {
            File.Delete(PartialFile);
        }

        var bytes = Utf8WithoutBom.GetBytes(RegistryJson.Serialize(registry));
        WritePartial(bytes);

        if (mainIsGood)
        {
            ReplaceWithRetry();
        }
        else
        {
            if (File.Exists(MainFile))
            {
                var aside = MainFile + CorruptSuffix + DateTime.UtcNow.ToString(CorruptTimeFormat, CultureInfo.InvariantCulture);
                File.Move(MainFile, aside);
                logger.LogWarning("The unreadable registry was kept as {Aside}.", aside);
            }

            File.Move(PartialFile, MainFile);
        }

        afterWrite?.Invoke(MainFile);
    }

    private void WritePartial(byte[] bytes)
    {
        using var stream = PrivateFile.CreateNew(PartialFile);
        stream.Write(bytes);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(stream.SafeFileHandle, PublishedMode);
        }

        stream.Flush(true);
    }

    private void ReplaceWithRetry()
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                File.Replace(PartialFile, MainFile, BakFile);
                return;
            }
            catch (IOException) when (attempt < ReplaceAttempts)
            {
                Thread.Sleep(ReplaceRetryDelay);
            }
        }
    }

    private void GuardPaths()
    {
        foreach (var path in new[] { MainFile, BakFile, PartialFile })
        {
            PathGuard.EnsureNoReparsePoint(path);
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

        var text = UnlockedFile.ReadAllText(path);
        RefuseNewer(SchemaVersionOf(path), path);
        try
        {
            var parsed = RegistryJson.Parse(text);
            problem = parsed.SchemaVersion != AtriumDefaults.RegistrySchemaVersion
                ? $"unknown schema version {parsed.SchemaVersion}"
                : RegistryValidator.Problem(parsed) ?? string.Empty;
            if (problem.Length > 0)
            {
                return false;
            }

            registry = parsed;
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

    private static int? SchemaVersionOf(string path)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(UnlockedFile.ReadAllText(path));
            return document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty(SchemaVersionProperty, out var version)
                && version.ValueKind == JsonValueKind.Number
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
