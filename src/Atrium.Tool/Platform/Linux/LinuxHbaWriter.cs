// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Text;
using Atrium.Tool.Postgres;

namespace Atrium.Tool.Platform.Linux;

/// <summary>
/// Renders <c>pg_hba.conf</c> of the Atrium cluster on Linux: only the local socket, only peer authentication through the map
/// <c>atrium</c> (<see cref="PgIdentWriter"/>), one line per app (its database, its role) plus the administration lines for the
/// <c>postgres</c> and backup roles, and a final reject for everything else including loopback TCP. The whole file is rendered each time.
/// </summary>
public static class LinuxHbaWriter
{
    private const string Header = "# Written by atrium; every change here is overwritten. Local socket, peer authentication through the map, nothing else.";
    private const string Method = "peer map=" + PgIdentWriter.MapName;
    private const string Local = "local";
    private const string MaintenanceDatabase = "all";
    private const string Everyone = "all";

    public static string Render(IEnumerable<HbaEntry> appEntries, string adminRole, string backupRole)
    {
        var text = new StringBuilder().Append(Header).Append('\n');
        Line(text, Local, MaintenanceDatabase, adminRole);
        Line(text, Local, MaintenanceDatabase, backupRole);
        foreach (var entry in appEntries.Distinct())
        {
            Line(text, Local, entry.Database, entry.Role);
        }

        Line(text, Local, Everyone, Everyone, "reject");
        Line(text, "host", Everyone, Everyone, "reject", "127.0.0.1/32");
        Line(text, "host", Everyone, Everyone, "reject", "::1/128");
        return text.ToString();
    }

    private static void Line(StringBuilder text, string type, string database, string role, string method = Method, string? address = null)
    {
        text.Append(type).Append(' ').Append(database).Append(' ').Append(role).Append(' ');
        if (address is not null)
        {
            text.Append(address).Append(' ');
        }

        text.Append(method).Append('\n');
    }
}
