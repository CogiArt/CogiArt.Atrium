// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Speech;

namespace Atrium.Tool.Tests.Ensure;

public sealed class FakeSpeechProbe : ISpeechProbe
{
    public int? Health { get; set; } = 200;

    public int? WithoutKey { get; set; } = 401;

    public string? Version { get; set; } = "1.3.0";

    public List<string> Calls { get; } = [];

    public string? LastBearer { get; private set; }

    public Task<int?> StatusAsync(Uri url, string? bearer, CancellationToken cancellationToken)
    {
        Calls.Add(url.AbsolutePath + (bearer is null ? " anonymous" : " bearer"));
        return Task.FromResult(url.AbsolutePath.EndsWith("/health", StringComparison.Ordinal) ? Health : WithoutKey);
    }

    public Task<string?> VersionAsync(Uri baseUrl, string bearer, CancellationToken cancellationToken)
    {
        Calls.Add("version " + baseUrl);
        LastBearer = bearer;
        return Task.FromResult(Version);
    }
}
