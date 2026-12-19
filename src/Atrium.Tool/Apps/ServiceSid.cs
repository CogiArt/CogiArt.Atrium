// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Text.RegularExpressions;

namespace Atrium.Tool.Apps;

/// <summary>
/// Checks that an app's service account is given as a security identifier (S-1-…), so it can never smuggle text into an ACL.
/// </summary>
public static partial class ServiceSid
{
    public static string Require(string serviceSid) =>
        Sid().IsMatch(serviceSid) ? serviceSid : throw new ArgumentException($"'{serviceSid}' is not a security identifier.", nameof(serviceSid));

    [GeneratedRegex(@"^S-1-[0-9]+(-[0-9]+)+\z", RegexOptions.CultureInvariant)]
    private static partial Regex Sid();
}
