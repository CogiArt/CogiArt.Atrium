// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Globalization;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Paths;
using Atrium.Tool.Platform.Windows;
using Microsoft.Extensions.Logging;

namespace Atrium.Tool.Payload;

/// <summary>
/// Installs the program files of a verified payload into versions\&lt;version&gt;: keeps an existing folder that matches the manifest;
/// otherwise copies into an administrator-only staging folder that is moved into place only after it verifies against the manifest
/// held in memory. A folder of another build is replaced only then (AtriumPostgres stopped first when it runs from there, the old
/// folder moved aside and removed), so a failed copy leaves the running version untouched.
/// </summary>
/// <param name="layout">Folders of this installation.</param>
/// <param name="rid">Runtime identifier of this machine.</param>
/// <param name="services">Stops the PostgreSQL and speech services running from a folder before it is replaced.</param>
/// <param name="acl">Sets the program folder ACLs.</param>
/// <param name="logger">Progress log.</param>
public sealed class ProgramFilesInstaller(AtriumLayout layout, string rid, IServiceManager services, IAclWriter acl, ILogger logger)
{
    private const int MoveAttempts = 10;
    private static readonly TimeSpan MoveRetryDelay = TimeSpan.FromSeconds(1);
    private static readonly string[] ServicesInVersion = [AtriumNames.PostgresService, AtriumNames.SpeechService];

    private static readonly TimeSpan ServiceTimeout = TimeSpan.FromMinutes(2);

    public string Install(string payloadDir, PayloadManifest manifest)
    {
        var versionDir = layout.ProgramRoot(manifest.AtriumVersion);
        if (Directory.Exists(versionDir) && Matches(versionDir, manifest))
        {
            return versionDir;
        }

        if (Directory.Exists(versionDir) && string.Equals(manifest.Channel, PayloadChannels.Release, StringComparison.Ordinal) && InstalledCopyIsIntact(versionDir))
        {
            throw new AtriumToolException(
                AtriumExitCode.Error,
                $"Two different builds carry the version {manifest.AtriumVersion}: the installed copy is intact and differs from this payload. Nothing was changed.");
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
            if (Directory.Exists(versionDir))
            {
                Replace(versionDir, staging);
            }
            else
            {
                Directory.Move(staging, versionDir);
            }
        }
        finally
        {
            DeleteQuietly(staging);
        }

        SweepLeftovers();
        logger.LogInformation("Program files of Atrium {Version} copied to {Folder}.", manifest.AtriumVersion, versionDir);
        return versionDir;
    }

    private bool InstalledCopyIsIntact(string versionDir)
    {
        try
        {
            var installed = PayloadManifest.Parse(File.ReadAllText(Path.Combine(versionDir, PayloadManifest.FileName)));
            PayloadVerifier.VerifyAgainst(versionDir, rid, installed);
            return true;
        }
        catch (Exception problem) when (problem is AtriumToolException or IOException or System.Text.Json.JsonException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private bool Matches(string versionDir, PayloadManifest manifest)
    {
        try
        {
            PayloadVerifier.VerifyAgainst(versionDir, rid, manifest);
            return true;
        }
        catch (AtriumToolException different)
        {
            logger.LogInformation("The program files in {Folder} are another build of the same version; they are replaced by the payload's copy.", versionDir);
            logger.LogDebug("Difference found: {Problem}", different.Message);
            return false;
        }
    }

    private void Replace(string versionDir, string staging)
    {
        var runsFromThere = ServicesInVersion
            .Where(name => services.BinaryPath(name)?.Contains(versionDir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) == true)
            .ToList();
        var aside = Path.Combine(layout.VersionsRoot, AtriumPaths.AsidePrefix + Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture));
        try
        {
            foreach (var name in runsFromThere)
            {
                services.Stop(name, ServiceTimeout);
            }

            MoveWithRetry(versionDir, aside);
        }
        catch
        {
            RestartIf(runsFromThere);
            throw;
        }

        try
        {
            Directory.Move(staging, versionDir);
        }
        catch
        {
            RollBack(aside, versionDir);
            RestartIf(runsFromThere);
            throw;
        }

        DeleteQuietly(aside);
    }

    private void MoveWithRetry(string source, string destination)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                Directory.Move(source, destination);
                return;
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException && attempt < MoveAttempts)
            {
                logger.LogInformation("{Folder} is still in use ({Problem}); trying again.", source, failure.Message);
                Thread.Sleep(MoveRetryDelay);
            }
        }
    }

    private void RollBack(string aside, string versionDir)
    {
        try
        {
            Directory.Move(aside, versionDir);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            logger.LogError("The previous program files could not be moved back from {Aside} to {Folder} ({Problem}).", aside, versionDir, failure.Message);
        }
    }

    private void RestartIf(IReadOnlyList<string> wereRunningFromThere)
    {
        foreach (var name in wereRunningFromThere)
        {
            try
            {
                services.Start(name, ServiceTimeout);
            }
            catch (Exception failure) when (failure is AtriumToolException or InvalidOperationException)
            {
                logger.LogError("{Service} could not be started again ({Problem}).", name, failure.Message);
            }
        }
    }

    private void SweepLeftovers()
    {
        if (!Directory.Exists(layout.VersionsRoot))
        {
            return;
        }

        foreach (var leftover in Directory.GetDirectories(layout.VersionsRoot, AtriumPaths.AsidePrefix + "*"))
        {
            DeleteQuietly(leftover);
        }
    }
    private void DeleteQuietly(string folder)
    {
        try
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, true);
            }
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning("{Folder} could not be removed ({Problem}); it is left behind.", folder, failure.Message);
        }
    }
}
