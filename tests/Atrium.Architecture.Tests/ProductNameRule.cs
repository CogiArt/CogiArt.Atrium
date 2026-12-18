// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Architecture.Tests;

/// <summary>
/// Reports a product source file whose path or content contains the name "Klacks"; only the file that lists the foreign services
/// Atrium must never touch may name them.
/// </summary>
internal static class ProductNameRule
{
    internal const string ForeignServiceNamesPath = "src/Atrium.Tool/Constants/ForeignServiceNames.cs";

    private const string ForbiddenName = "Klacks";

    internal static bool Offends(string relativePath, string content) =>
        !string.Equals(relativePath, ForeignServiceNamesPath, StringComparison.Ordinal)
        && (relativePath.Contains(ForbiddenName, StringComparison.OrdinalIgnoreCase)
            || content.Contains(ForbiddenName, StringComparison.OrdinalIgnoreCase));
}
