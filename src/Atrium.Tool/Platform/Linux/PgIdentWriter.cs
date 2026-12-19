// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Text;
using System.Text.RegularExpressions;

namespace Atrium.Tool.Platform.Linux;

/// <summary>
/// Renders <c>pg_ident.conf</c> of the Atrium cluster: map <c>atrium</c> sends each operating-system user to the one database role it may
/// act as (an app's OS user to the app's role, root to the backup role, postgres to postgres). The whole file is rendered from the
/// entries, so no hand edit survives and no entry can be smuggled in through a name.
/// </summary>
public static partial class PgIdentWriter
{
    public const string MapName = "atrium";
    private const string Header = "# MAPNAME SYSTEM-USERNAME PG-USERNAME (written by atrium, do not edit)\n";

    public static string Render(IEnumerable<(string OsUser, string Role)> entries)
    {
        var text = new StringBuilder(Header);
        foreach (var (osUser, role) in entries.OrderBy(entry => entry.OsUser, StringComparer.Ordinal).ThenBy(entry => entry.Role, StringComparer.Ordinal))
        {
            if (!Name().IsMatch(osUser) || !Name().IsMatch(role))
            {
                throw new ArgumentException($"'{osUser}' or '{role}' is not a plain user name.");
            }

            text.Append(MapName).Append(' ').Append(osUser).Append(' ').Append(role).Append('\n');
        }

        return text.ToString();
    }

    [GeneratedRegex(@"^[a-z_][a-z0-9_-]{0,31}\z", RegexOptions.CultureInvariant)]
    private static partial Regex Name();
}
