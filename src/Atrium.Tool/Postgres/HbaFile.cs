// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Text;
using Atrium.Tool.Constants;
using Atrium.Tool.Paths;

namespace Atrium.Tool.Postgres;

/// <summary>
/// The cluster's pg_hba.conf as a file: always rendered whole with the atrium_admin line first, replaced atomically through a
/// .partial file, and restorable byte for byte from what <see cref="Read"/> returned.
/// </summary>
public static class HbaFile
{
    public const string FileName = "pg_hba.conf";

    private const string PartialSuffix = ".partial";

    public static HbaEntry AdminEntry { get; } = new(NpgsqlPostgresAdmin.MaintenanceDatabase, AtriumNames.AdminRole);

    public static byte[] Read(string dataDir)
    {
        var path = PathOf(dataDir);
        PathGuard.EnsureNoReparsePoint(path);
        return File.ReadAllBytes(path);
    }

    public static void Write(string dataDir, IEnumerable<HbaEntry> entries) =>
        Replace(dataDir, Encoding.ASCII.GetBytes(PgHbaWriter.Render([AdminEntry, .. entries])));

    public static void Restore(string dataDir, byte[] previous) => Replace(dataDir, previous);

    private static void Replace(string dataDir, byte[] content)
    {
        var path = PathOf(dataDir);
        var partial = path + PartialSuffix;
        PathGuard.EnsureNoReparsePoint(path);
        PathGuard.EnsureNoReparsePoint(partial);
        File.WriteAllBytes(partial, content);
        File.Move(partial, path, overwrite: true);
    }

    private static string PathOf(string dataDir) => Path.Combine(dataDir, FileName);
}
