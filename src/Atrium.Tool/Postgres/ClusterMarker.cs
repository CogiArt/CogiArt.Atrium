// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Text;
using System.Text.Json;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Paths;

namespace Atrium.Tool.Postgres;

/// <summary>
/// The atrium-cluster.json marker in a data folder: proof that Atrium created this cluster for this installation. A cluster folder
/// without it, or with another installation's id, is never touched (exit 1), which keeps Atrium away from foreign clusters.
/// </summary>
/// <param name="InstallId">Installation that created the cluster.</param>
/// <param name="Major">PostgreSQL major of the cluster.</param>
/// <param name="CreatedAt">When the marker was written (after initdb succeeded).</param>
public sealed record ClusterMarker(Guid InstallId, int Major, DateTimeOffset CreatedAt)
{
    private static readonly Encoding Utf8WithoutBom = new UTF8Encoding(false);

    public static ClusterMarker? CheckOwnership(string dataDir, Guid installId)
    {
        if (!Directory.Exists(dataDir) || !Directory.EnumerateFileSystemEntries(dataDir).Any())
        {
            return null;
        }

        var path = Path.Combine(dataDir, AtriumNames.ClusterMarkerFile);
        ClusterMarker? marker = null;
        try
        {
            marker = File.Exists(path) ? JsonSerializer.Deserialize(UnlockedFile.ReadAllText(path), ClusterMarkerJson.Default.ClusterMarker) : null;
        }
        catch (JsonException)
        {
            marker = null;
        }

        if (marker is null || marker.InstallId != installId)
        {
            throw new AtriumToolException(
                AtriumExitCode.Error,
                $"{dataDir} holds a cluster or files that this Atrium installation did not create; it is not touched.");
        }

        return marker;
    }

    public void Write(string dataDir) =>
        File.WriteAllText(Path.Combine(dataDir, AtriumNames.ClusterMarkerFile), JsonSerializer.Serialize(this, ClusterMarkerJson.Default.ClusterMarker), Utf8WithoutBom);
}
