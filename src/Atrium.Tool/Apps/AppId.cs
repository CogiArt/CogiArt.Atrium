// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Tool.Apps;

/// <summary>
/// Validated app id (see <see cref="IdentifierRule"/>); the only way from a command-line value to a database, role, folder or
/// secrets file name.
/// </summary>
public readonly record struct AppId
{
    private const string What = "app id";
    private readonly string? _value;

    private AppId(string value) => _value = value;

    public string Value => _value ?? throw new InvalidOperationException("An AppId must come from AppId.Parse.");

    public static AppId Parse(string raw) => new(IdentifierRule.Check(raw, What));

    public override string ToString() => Value;
}
