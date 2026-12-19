// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Net;

namespace Atrium.Tool.Speech;

public interface ISpeechModelClient
{
    Task<HttpStatusCode?> InstallAsync(Uri baseUrl, string adminToken, string model, CancellationToken cancellationToken);
}
