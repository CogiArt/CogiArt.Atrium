// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Tool.Speech;

public interface ISpeechProbe
{
    Task<int?> StatusAsync(Uri url, string? bearer, CancellationToken cancellationToken);

    Task<string?> VersionAsync(Uri baseUrl, string bearer, CancellationToken cancellationToken);
}
