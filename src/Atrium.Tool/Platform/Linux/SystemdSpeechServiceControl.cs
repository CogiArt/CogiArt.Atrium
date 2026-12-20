// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Speech;

namespace Atrium.Tool.Platform.Linux;

/// <summary>
/// The speech service control on Linux: the atrium-speech systemd unit.
/// </summary>
/// <param name="systemd">Writes and controls the units.</param>
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class SystemdSpeechServiceControl(ISystemd systemd) : ISpeechServiceControl
{
    public bool Exists() => systemd.UnitExists(LinuxSpeechProvisioner.UnitName);

    public void Stop(TimeSpan timeout) => systemd.Stop(LinuxSpeechProvisioner.UnitName);

    public void Start(TimeSpan timeout) => systemd.Start(LinuxSpeechProvisioner.UnitName);
}
