// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Atrium.Tool.Constants;

namespace Atrium.Tool.Speech;

/// <summary>
/// Asks the local speech service over HTTP without a proxy and without an Origin header (the service answers 403 to any Origin):
/// the status code of a GET, and the version from GET /version with a bearer token. Unreachable or timed out counts as no answer.
/// </summary>
public sealed class HttpSpeechProbe : ISpeechProbe
{
    public const string HealthPath = "health";
    public const string VersionPath = "version";
    private const string BearerScheme = "Bearer";
    private const string VersionProperty = "version";
    private static readonly HttpClient Client = new(new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false })
    {
        Timeout = TimeSpan.FromSeconds(AtriumDefaults.SpeechProbeTimeoutSeconds),
    };

    public async Task<HttpStatusCode?> StatusAsync(Uri url, string? bearer, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await Client.SendAsync(Request(url, bearer), cancellationToken).ConfigureAwait(false);
            return response.StatusCode;
        }
        catch (Exception failure) when (failure is HttpRequestException || (failure is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return null;
        }
    }

    public async Task<string?> VersionAsync(Uri baseUrl, string bearer, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await Client.SendAsync(Request(new Uri(baseUrl, VersionPath), bearer), cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
            return body.RootElement.TryGetProperty(VersionProperty, out var version) ? version.GetString() : null;
        }
        catch (Exception failure) when (failure is HttpRequestException or JsonException or InvalidOperationException
            || (failure is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return null;
        }
    }

    private static HttpRequestMessage Request(Uri url, string? bearer)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (bearer is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue(BearerScheme, bearer);
        }

        return request;
    }
}
