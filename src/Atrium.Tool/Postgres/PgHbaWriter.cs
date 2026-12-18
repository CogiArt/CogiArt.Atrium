// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Text;
using Atrium.Tool.Constants;

namespace Atrium.Tool.Postgres;

/// <summary>
/// Renders the whole pg_hba.conf of the Atrium cluster: one "host &lt;db&gt; &lt;role&gt; 127.0.0.1/32 scram-sha-256" line per
/// entry, nothing else (no local, no all, no other address), so a role reaches only the databases it is listed for.
/// </summary>
public static class PgHbaWriter
{
    private const string Header = "# Written by atrium; every change here is overwritten. Only loopback, only scram-sha-256, never all.";
    private const string Method = "scram-sha-256";
    private const string ConnectionType = "host";
    private const string LoopbackMask = "/32";

    public static string Render(IEnumerable<HbaEntry> entries)
    {
        var text = new StringBuilder().Append(Header).Append('\n');
        foreach (var entry in entries.Distinct())
        {
            text.Append(ConnectionType).Append(' ').Append(entry.Database).Append(' ').Append(entry.Role).Append(' ')
                .Append(AtriumDefaults.LoopbackAddress).Append(LoopbackMask).Append(' ').Append(Method).Append('\n');
        }

        return text.ToString();
    }
}
