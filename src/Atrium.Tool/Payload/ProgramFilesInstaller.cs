// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Globalization;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Paths;
using Atrium.Tool.Platform.Windows;
using Microsoft.Extensions.Logging;

namespace Atrium.Tool.Payload;

/// <summary>
/// Installs the program files of a verified payload into versions\&lt;version&gt;: keeps an existing folder that matches the manifest,
/// replaces one of another build (stopping AtriumPostgres first when it runs from there), and copies a new one through an
/// administrator-only staging folder that is moved into place only after it verifies against the manifest held in memory.
/// </summary>
/// <param name="layout">Folders of this installation.</param>
/// <param name="rid">Runtime identifier of this machine.</param>
/// <param name="services">Stops the PostgreSQL service before its folder is replaced.</param>
/// <param name="acl">Sets the program folder ACLs.</param>
/// <param name="logger">Progress log.</param>
public sealed class ProgramFilesInstaller(AtriumLayout layout, string rid, IServiceManager services, IAclWriter acl, ILogger logger)
{
    private static readonly TimeSpan ServiceTimeout = TimeSpan.FromMinutes(2);

    public string Install(string payloadDir, PayloadManifest manifest)
    {
        var versionDir = layout.ProgramRoot(manifest.AtriumVersion);
        if (Directory.Exists(versionDir))
        {
            try
            {
                PayloadVerifier.VerifyAgainst(versionDir, rid, manifest);
                return versionDir;
            }
            catch (AtriumToolException different)
            {
                logger.LogWarning("The program files in {Folder} differ from the payload ({Problem}); copying them again.", versionDir, different.Message);
                var binaryPath = services.BinaryPath(AtriumNames.PostgresService);
                if (binaryPath?.Contains(versionDir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) == true)
                {
                    services.Stop(AtriumNames.PostgresService, ServiceTimeout);
                }

                Directory.Delete(versionDir, true);
            }
        }

        foreach (var folder in new[] { layout.ProgramBase, layout.VersionsRoot })
        {
            acl.SetExclusive(folder, WindowsAtriumLayout.ProgramAcl);
        }

        var staging = Path.Combine(layout.VersionsRoot, AtriumPaths.StagingPrefix + Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture));
        try
        {
            acl.SetExclusive(staging, WindowsAtriumLayout.ProgramAcl);
            PayloadCopier.Copy(payloadDir, staging, manifest);
            PayloadVerifier.VerifyAgainst(staging, rid, manifest);
            Directory.Move(staging, versionDir);
        }
        finally
        {
            if (Directory.Exists(staging))
            {
                Directory.Delete(staging, true);
            }
        }

        logger.LogInformation("Program files of Atrium {Version} copied to {Folder}.", manifest.AtriumVersion, versionDir);
        return versionDir;
    }
}
