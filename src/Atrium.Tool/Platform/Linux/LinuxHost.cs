// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Runtime.Versioning;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Logging;
using Atrium.Tool.Paths;
using Atrium.Tool.Processes;
using Microsoft.Extensions.Logging;

namespace Atrium.Tool.Platform.Linux;

/// <summary>
/// The parts every Linux command needs: it refuses to run unless root, opens the log and builds the process runner, the systemd
/// manager and the cluster provisioner on the real system. Dispose it when the command ends.
/// </summary>
[UnsupportedOSPlatform("windows")]
public sealed class LinuxHost : IDisposable
{
    private readonly AtriumLog _log;

    private LinuxHost(AtriumLayout layout, AtriumLog log, SecretRedactor redactor)
    {
        Layout = layout;
        _log = log;
        Redactor = redactor;
        Factory = new AtriumLoggerFactory(log);
        Runner = new ProcessRunner(Factory.CreateLogger<ProcessRunner>());
        Systemd = new SystemdManager(Runner, SystemdManager.ProductionUnitFolder);
        Provisioner = new LinuxClusterProvisioner(layout, Runner, Systemd, TimeProvider.System, Factory.CreateLogger<LinuxClusterProvisioner>());
    }

    public AtriumLayout Layout { get; }

    public SecretRedactor Redactor { get; }

    public AtriumLoggerFactory Factory { get; }

    public ProcessRunner Runner { get; }

    public SystemdManager Systemd { get; }

    public LinuxClusterProvisioner Provisioner { get; }

    public static LinuxHost Open(string command, SecretRedactor redactor, TextWriter error)
    {
        if (!Environment.IsPrivilegedProcess)
        {
            throw new AtriumToolException(AtriumExitCode.Error, $"{command} needs root; nothing was changed.");
        }

        var layout = LinuxAtriumLayout.Production();
        Directory.CreateDirectory(layout.Logs);
        return new LinuxHost(layout, new AtriumLog(redactor, [new TextWriterLogSink(error), new FileLogSink(layout.Logs)], TimeProvider.System), redactor);
    }

    public void Dispose() => _log.Dispose();
}
