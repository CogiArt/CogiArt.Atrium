// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Net;
using System.Net.Http.Headers;
using Atrium.Tool.Constants;

namespace Atrium.Tool.Speech;

/// <summary>
/// Asks the speech service to install a model (POST v1/models/{id} with the admin token). The call answers only when the download is
/// done, so it has no short timeout; the caller's token and the install limit end it. Unreachable counts as no answer.
/// </summary>
public sealed class HttpSpeechModelClient : ISpeechModelClient
{
    public const string ModelsPath = "v1/models/";
    private const string BearerScheme = "Bearer";
    private static readonly HttpClient Client = new(new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false })
    {
        Timeout = Timeout.InfiniteTimeSpan,
    };

    public async Task<HttpStatusCode?> InstallAsync(Uri baseUrl, string adminToken, string model, CancellationToken cancellationToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(TimeSpan.FromMinutes(AtriumDefaults.ModelInstallTimeoutMinutes));
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(baseUrl, ModelsPath + Uri.EscapeDataString(model)));
        request.Headers.Authorization = new AuthenticationHeaderValue(BearerScheme, adminToken);
        try
        {
            using var response = await Client.SendAsync(request, limit.Token).ConfigureAwait(false);
            return response.StatusCode;
        }
        catch (Exception failure) when (failure is HttpRequestException || (failure is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return null;
        }
    }
}
