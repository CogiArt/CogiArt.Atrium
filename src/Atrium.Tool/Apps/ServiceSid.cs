// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Text.RegularExpressions;
using Atrium.Tool.Constants;

namespace Atrium.Tool.Apps;

/// <summary>
/// Checks that an app's service account is given as a security identifier (S-1-…), so it can never smuggle text into an ACL, and that
/// it is not a group of many accounts (Everyone, Authenticated Users, Users, Interactive, Anonymous) or Atrium's own PostgreSQL account,
/// which would hand the app's secrets and backups to them.
/// </summary>
public static partial class ServiceSid
{
    private const string Everyone = "S-1-1-0";
    private const string Interactive = "S-1-5-4";
    private const string Anonymous = "S-1-5-7";

    private static readonly string[] Refused =
        [Everyone, Interactive, Anonymous, WellKnownSids.AuthenticatedUsers, WellKnownSids.Users, WellKnownSids.NetworkService];

    public static bool IsSid(string value) => Sid().IsMatch(value);

    public static string Require(string serviceSid)
    {
        if (!IsSid(serviceSid))
        {
            throw new ArgumentException($"'{serviceSid}' is not a security identifier.", nameof(serviceSid));
        }

        return Refused.Contains(serviceSid, StringComparer.OrdinalIgnoreCase)
            ? throw new ArgumentException($"'{serviceSid}' stands for many accounts or for Atrium itself; an app needs its own service account.", nameof(serviceSid))
            : serviceSid;
    }

    [GeneratedRegex(@"^S-1-[0-9]+(-[0-9]+)+\z", RegexOptions.CultureInvariant)]
    private static partial Regex Sid();
}
