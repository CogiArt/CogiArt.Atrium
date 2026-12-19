// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Text.RegularExpressions;
using Atrium.Tool.Apps;
using Atrium.Tool.Cli;
using Atrium.Tool.Paths;

namespace Atrium.Tool.Registry;

/// <summary>
/// Checks what the type system cannot: every name in the registry that later becomes an SQL identifier or a path follows the
/// identifier rule, ports lie in the user range and folders are absolute local paths (Windows drive or Unix form, whatever the reading platform). Returns the first problem, or null.
/// </summary>
public static partial class RegistryValidator
{
    private const int LowestPort = 1024;
    private const int HighestPort = 65535;

    public static string? Problem(AtriumRegistry registry)
    {
        try
        {
            Port(registry.Postgres.Port);
            Folder(registry.Postgres.DataDir);
            Folder(registry.Postgres.BinDir);
            Folder(registry.Backup.TargetDir);
            if (registry.Backup.SecondTargetDir is { } second && !Backup.SecondTargetPath.IsAcceptable(second))
            {
                throw new AtriumToolException(Constants.AtriumExitCode.Error, $"'{second}' is not a folder path or a network share path");
            }

            foreach (var cluster in registry.Postgres.FallbackClusters)
            {
                Folder(cluster.DataDir);
            }

            foreach (var app in registry.Postgres.PendingMajor?.AppsBelow ?? [])
            {
                AppId.Parse(app);
            }

            if (registry.Stt is not null)
            {
                Port(registry.Stt.Port);
            }

            foreach (var app in registry.Apps)
            {
                AppId.Parse(app.Id);
                DatabaseName.Parse(app.Database);
                AppId.Parse(app.Role);
                AppId.Parse(app.SttClient);
                Folder(app.KeyringDir);
                Folder(app.KeyringCertFile);
                Folder(app.KeyringCertPasswordFile);
                Folder(app.CredentialsDir);
            }

            foreach (var retained in registry.Retained)
            {
                AppId.Parse(retained.App);
                AppId.Parse(retained.Role);
                if (!RetainedDatabase().IsMatch(retained.Database))
                {
                    return $"retained database '{retained.Database}' is not a valid name";
                }
            }

            return null;
        }
        catch (AtriumToolException failure)
        {
            return failure.Message;
        }
    }

    private static void Port(int port)
    {
        if (port is < LowestPort or > HighestPort)
        {
            throw new AtriumToolException(Constants.AtriumExitCode.Error, $"port {port} is outside {LowestPort}-{HighestPort}");
        }
    }

    private static void Folder(string? path)
    {
        if (path is not null && !PathGuard.IsWindowsDrivePath(path) && !PathGuard.IsUnixAbsolutePath(path))
        {
            throw new AtriumToolException(Constants.AtriumExitCode.Error, $"'{path}' is not an absolute local path");
        }
    }

    [GeneratedRegex(@"^[a-z][a-z0-9_]{1,62}\z", RegexOptions.CultureInvariant)]
    private static partial Regex RetainedDatabase();
}
