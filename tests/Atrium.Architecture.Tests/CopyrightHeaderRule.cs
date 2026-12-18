// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Text;

namespace Atrium.Architecture.Tests;

/// <summary>
/// Checks byte by byte that line 1 of a source file is exactly the copyright header; a UTF-8 byte order mark before it or any
/// further text on that line fails.
/// </summary>
internal static class CopyrightHeaderRule
{
    internal const string Header = "// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only";

    private static readonly byte[] HeaderBytes = Encoding.UTF8.GetBytes(Header);

    private const byte CarriageReturn = (byte)'\r';
    private const byte LineFeed = (byte)'\n';

    internal static bool HasHeader(byte[] content) =>
        content.Length >= HeaderBytes.Length
        && content.AsSpan(0, HeaderBytes.Length).SequenceEqual(HeaderBytes)
        && (content.Length == HeaderBytes.Length || content[HeaderBytes.Length] is CarriageReturn or LineFeed);
}
