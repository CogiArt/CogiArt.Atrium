// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Globalization;

namespace Atrium.Tool.Apps;

/// <summary>
/// Validated database name with the same rule as an app id (base at most 30 characters), so the retained and pre-restore names
/// built from it stay within PostgreSQL's 63-byte identifier limit.
/// </summary>
public readonly record struct DatabaseName
{
    public const int PostgresIdentifierMaxBytes = 63;

    private const string What = "database name";
    private const string RetainedInfix = "_retained_";
    private const string PreRestoreInfix = "_prerestore_";
    private const string RetainedDateFormat = "yyyyMMdd";
    private const string PreRestoreTimeFormat = "yyyyMMddHHmmss";
    private readonly string? _value;

    private DatabaseName(string value) => _value = value;

    public string Value => _value ?? throw new InvalidOperationException("A DatabaseName must come from DatabaseName.Parse.");

    public static DatabaseName Parse(string raw) => new(IdentifierRule.Check(raw, What));

    public static DatabaseName From(AppId app) => new(app.Value);

    public static bool TryLiveOf(string retained, out DatabaseName live)
    {
        var start = retained.Length - RetainedDateFormat.Length - RetainedInfix.Length;
        var isRetained = start > 0
            && string.CompareOrdinal(retained, start, RetainedInfix, 0, RetainedInfix.Length) == 0
            && retained[(start + RetainedInfix.Length)..].All(char.IsAsciiDigit);
        live = default;
        if (!isRetained)
        {
            return false;
        }

        try
        {
            live = Parse(retained[..start]);
            return true;
        }
        catch (Cli.AtriumToolException)
        {
            return false;
        }
    }

    public string Retained(DateOnly day) => Value + RetainedInfix + day.ToString(RetainedDateFormat, CultureInfo.InvariantCulture);

    public string PreRestore(DateTime utc) => Value + PreRestoreInfix + utc.ToString(PreRestoreTimeFormat, CultureInfo.InvariantCulture);

    public override string ToString() => Value;
}
