// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Legacy;
using Atrium.Tool.Paths;
using Atrium.Tool.Platform.Windows;
using Atrium.Tool.Ports;

using Atrium.Tool.Speech;

namespace Atrium.Tool.Ensure;

/// <summary>
/// Operating-system services ensure works through, replaceable by fakes in unit tests.
/// </summary>
/// <param name="Tasks">Creates the nightly backup task.</param>
/// <param name="PortOwner">Name of the service or process listening on a port, or null when unknown.</param>
/// <param name="SpeechProbe">HTTP checks against the local speech service.</param>
/// <param name="UrlScheme">Registers the atrium-keyhelper: URL scheme.</param>
public sealed record EnsurePlatform(
    IServiceManager Services,
    IAclWriter Acl,
    IArpEntryWriter Arp,
    ITaskScheduler Tasks,
    IEventLogSource EventSource,
    ILegacyAuditusDetector LegacyAuditus,
    IPortProbe PortProbe,
    Func<int, string?> PortOwner,
    ISpeechProbe SpeechProbe,
    IUrlSchemeWriter UrlScheme);
