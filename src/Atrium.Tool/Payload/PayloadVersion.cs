// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Globalization;
using System.Text.RegularExpressions;

namespace Atrium.Tool.Payload;

/// <summary>
/// Three-part numeric version (major.minor.patch) of an Atrium payload, compared numerically so 1.0.10 is newer than 1.0.9.
/// </summary>
public readonly partial record struct PayloadVersion(int Major, int Minor, int Patch) : IComparable<PayloadVersion>
{
    public static PayloadVersion Parse(string raw)
    {
        var match = Pattern().Match(raw);
        if (!match.Success)
        {
            throw new FormatException($"'{raw}' is not a version of the form major.minor.patch.");
        }

        return new PayloadVersion(Part(match, nameof(Major)), Part(match, nameof(Minor)), Part(match, nameof(Patch)));
    }

    public static bool TryParse(string? raw, out PayloadVersion version)
    {
        var match = Pattern().Match(raw ?? string.Empty);
        version = match.Success ? new PayloadVersion(Part(match, nameof(Major)), Part(match, nameof(Minor)), Part(match, nameof(Patch))) : default;
        return match.Success;
    }

    public static bool operator >(PayloadVersion left, PayloadVersion right) => left.CompareTo(right) > 0;

    public static bool operator <(PayloadVersion left, PayloadVersion right) => left.CompareTo(right) < 0;

    public static bool operator >=(PayloadVersion left, PayloadVersion right) => left.CompareTo(right) >= 0;

    public static bool operator <=(PayloadVersion left, PayloadVersion right) => left.CompareTo(right) <= 0;

    public int CompareTo(PayloadVersion other) =>
        Major != other.Major ? Major.CompareTo(other.Major)
        : Minor != other.Minor ? Minor.CompareTo(other.Minor)
        : Patch.CompareTo(other.Patch);

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Major}.{Minor}.{Patch}");

    private static int Part(Match match, string name) => int.Parse(match.Groups[name].Value, NumberStyles.None, CultureInfo.InvariantCulture);

    [GeneratedRegex(@"^(?<Major>[0-9]{1,9})\.(?<Minor>[0-9]{1,9})\.(?<Patch>[0-9]{1,9})\z", RegexOptions.CultureInvariant)]
    private static partial Regex Pattern();
}
