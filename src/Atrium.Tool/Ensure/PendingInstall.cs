// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Text;
using System.Text.Json;
using Atrium.Tool.Paths;

namespace Atrium.Tool.Ensure;

/// <summary>
/// admin\install-pending.json: installation id and port of a first install, written before the cluster is created and deleted once
/// the registry is written, so a first install that fails half-way is repaired by the next ensure on the same cluster and port. The
/// admin folder is writable by administrators only, which is what makes the file trustworthy.
/// </summary>
/// <param name="InstallId">Id the cluster marker carries.</param>
/// <param name="Port">Port the cluster was configured with.</param>
/// <param name="CreatedDataDir">True only once this install has created the data folder itself (recorded right after creating it);
/// only then is a half-created folder deleted by the next ensure, so a folder Atrium did not create is never touched.</param>
public sealed record PendingInstall(Guid InstallId, int Port, bool CreatedDataDir)
{
    private const string FileName = "install-pending.json";
    private static readonly Encoding Utf8WithoutBom = new UTF8Encoding(false);

    public static PendingInstall? Read(AtriumLayout layout)
    {
        var path = PathOf(layout);
        PathGuard.EnsureNoReparsePoint(path);
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize(File.ReadAllText(path), PendingInstallJson.Default.PendingInstall);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public void Write(AtriumLayout layout)
    {
        var path = PathOf(layout);
        PathGuard.EnsureNoReparsePoint(path);
        File.WriteAllText(path, JsonSerializer.Serialize(this, PendingInstallJson.Default.PendingInstall), Utf8WithoutBom);
    }

    public static void Delete(AtriumLayout layout) => File.Delete(PathOf(layout));

    private static string PathOf(AtriumLayout layout) => Path.Combine(layout.Admin, FileName);
}
