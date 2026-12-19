// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;

namespace Atrium.Tool.Apps;

/// <summary>
/// The user secrets file of a project, as <c>dotnet user-secrets</c> keeps it: the path comes from the project's UserSecretsId (one
/// plain folder name below the per-user root, never a traversal), the existing file must be a JSON object, and a write keeps every
/// other key and replaces the file in one step (owner-only on Linux and macOS).
/// </summary>
/// <param name="Path">Full path of secrets.json.</param>
/// <param name="Secrets">The keys already in the file.</param>
public sealed partial record UserSecretsFile(string Path, JsonObject Secrets)
{
    private const string UserSecretsIdElement = "UserSecretsId";
    private const string SecretsFile = "secrets.json";
    private const string PartialPrefix = "ignore.";
    private const string PartialSuffix = ".partial";
    private const string UniqueFormat = "N";
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    public static UserSecretsFile Load(string project, string userSecretsRoot)
    {
        if (!File.Exists(project))
        {
            throw new AtriumToolException(AtriumExitCode.Usage, $"The project file {project} does not exist.");
        }

        using var reader = XmlReader.Create(project, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        var id = XDocument.Load(reader).Descendants(UserSecretsIdElement).Select(element => element.Value.Trim()).FirstOrDefault();
        var root = System.IO.Path.GetFullPath(userSecretsRoot);
        var path = id is not null && SecretsId().IsMatch(id) ? System.IO.Path.GetFullPath(System.IO.Path.Combine(root, id, SecretsFile)) : null;
        if (path is null || !path.StartsWith(root + System.IO.Path.DirectorySeparatorChar, StringComparison.Ordinal))
        {
            throw new AtriumToolException(AtriumExitCode.Error, $"{project} has no valid {UserSecretsIdElement}; run dotnet user-secrets init first. Nothing was changed.");
        }

        return new UserSecretsFile(path, ReadExisting(path));
    }

    public void Write(string key, string value)
    {
        Secrets[key] = value;
        var folder = System.IO.Path.GetDirectoryName(Path)!;
        Directory.CreateDirectory(folder);
        var partial = System.IO.Path.Combine(folder, PartialPrefix + Guid.NewGuid().ToString(UniqueFormat, CultureInfo.InvariantCulture) + PartialSuffix);
        try
        {
            var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
            if (!OperatingSystem.IsWindows())
            {
                options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            }

            using (var stream = new FileStream(partial, options))
            using (var writer = new StreamWriter(stream))
            {
                writer.Write(Secrets.ToJsonString(Indented));
            }

            File.Move(partial, Path, overwrite: true);
        }
        finally
        {
            File.Delete(partial);
        }
    }

    private static JsonObject ReadExisting(string path)
    {
        if (!File.Exists(path))
        {
            return [];
        }

        try
        {
            return JsonNode.Parse(File.ReadAllText(path)) as JsonObject
                ?? throw new AtriumToolException(AtriumExitCode.Error, $"{path} is not a JSON object; fix or remove it first. Nothing was changed.");
        }
        catch (JsonException)
        {
            throw new AtriumToolException(AtriumExitCode.Error, $"{path} is not valid JSON; fix or remove it first. Nothing was changed.");
        }
    }

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9._-]{0,99}\z", RegexOptions.CultureInvariant)]
    private static partial Regex SecretsId();
}
