using System.Diagnostics;
using TavoSoft.App.Data.Configurations;
using TavoSoft.App.Data.Entities;

namespace TavoSoft.App.Common.Integrations;

public sealed record ThirdPartyResponseOutcome(
    bool IsSuccess,
    string? ExternalReferenceId = null,
    string? ErrorCode = null,
    string? ErrorMessage = null);

public delegate ThirdPartyResponseOutcome ThirdPartyResponseClassifier(
    int statusCode,
    string? responseBody);

public sealed record ThirdPartyCallMetadata(
    string? ApiName = null,
    string? Operation = null,
    string? TargetIdentifier = null,
    ThirdPartyResponseClassifier? ResponseClassifier = null);

public static class ThirdPartyHttpRequestOptionsExtensions
{
    public static readonly HttpRequestOptionsKey<ThirdPartyCallMetadata> MetadataKey =
        new("TavoSoft.ThirdPartyCallMetadata");

    public static void SetThirdPartyCallMetadata(
        this HttpRequestMessage request,
        string operation,
        string? targetIdentifier = null,
        string? apiName = null,
        ThirdPartyResponseClassifier? responseClassifier = null)
    {
        ArgumentNullException.ThrowIfNull(request);
        request.Options.Set(MetadataKey, new ThirdPartyCallMetadata(
            ApiName: apiName,
            Operation: operation,
            TargetIdentifier: targetIdentifier,
            ResponseClassifier: responseClassifier));
    }
}

/// <summary>
/// Outbound HttpClient interceptor that automatically captures sanitized request/response headers,
/// payloads, timing, and business outcome into third_party_api_logs for every 3rd-party HTTP call.
/// </summary>
public sealed class ThirdPartyApiHttpLoggingInterceptor(
    string defaultApiName,
    IThirdPartyApiLogger apiLogger) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        request.Options.TryGetValue(ThirdPartyHttpRequestOptionsExtensions.MetadataKey, out ThirdPartyCallMetadata? metadata);
        string apiName = !string.IsNullOrWhiteSpace(metadata?.ApiName) ? metadata.ApiName : defaultApiName;
        string operation = !string.IsNullOrWhiteSpace(metadata?.Operation)
            ? metadata.Operation
            : (request.RequestUri?.AbsolutePath.Trim('/') is { Length: > 0 } path ? path : "HttpCall");

        string endpoint = request.RequestUri?.ToString() ?? string.Empty;
        string method = request.Method.Method;
        string? requestContentType = request.Content?.Headers.ContentType?.MediaType;
        string? requestHeaders = CollectHeaders(request.Headers, request.Content?.Headers);
        string? requestPayload = request.Content is not null
            ? await ReadBoundedContentAsync(request.Content, cancellationToken)
            : null;

        Stopwatch sw = Stopwatch.StartNew();
        HttpResponseMessage? response = null;
        string? responseHeaders = null;
        string? responsePayload = null;
        string? responseContentType = null;
        int? statusCode = null;
        ThirdPartyResponseOutcome outcome;

        try
        {
            response = await base.SendAsync(request, cancellationToken);
            sw.Stop();

            statusCode = (int)response.StatusCode;
            responseContentType = response.Content?.Headers.ContentType?.MediaType;
            responseHeaders = CollectHeaders(response.Headers, response.Content?.Headers);

            if (response.Content is not null)
            {
                await response.Content.LoadIntoBufferAsync(ThirdPartyApiLogConfig.MaxPayloadLength * 4, cancellationToken);
                responsePayload = await ReadBoundedContentAsync(response.Content, cancellationToken);
            }

            if (metadata?.ResponseClassifier is not null)
            {
                outcome = metadata.ResponseClassifier(statusCode.Value, responsePayload);
            }
            else
            {
                outcome = response.IsSuccessStatusCode
                    ? new ThirdPartyResponseOutcome(IsSuccess: true)
                    : new ThirdPartyResponseOutcome(
                        IsSuccess: false,
                        ErrorCode: $"HTTP_{statusCode.Value}",
                        ErrorMessage: response.ReasonPhrase ?? $"HTTP {statusCode.Value}");
            }
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            sw.Stop();
            outcome = new ThirdPartyResponseOutcome(
                IsSuccess: false,
                ErrorCode: "TIMEOUT",
                ErrorMessage: ex.Message);

            await WriteLogAsync();
            throw;
        }
        catch (Exception ex)
        {
            sw.Stop();
            outcome = new ThirdPartyResponseOutcome(
                IsSuccess: false,
                ErrorCode: ex.GetType().Name,
                ErrorMessage: ex.Message);

            await WriteLogAsync();
            throw;
        }

        await WriteLogAsync();
        return response;

        async Task WriteLogAsync()
        {
            await apiLogger.LogAsync(
                new ThirdPartyApiLogEntry(
                    Direction: ThirdPartyApiDirection.Outbound,
                    ApiName: apiName,
                    Operation: operation,
                    HttpMethod: method,
                    Endpoint: endpoint,
                    RequestHeaders: requestHeaders,
                    RequestPayload: requestPayload,
                    ResponseStatusCode: statusCode,
                    ResponseHeaders: responseHeaders,
                    ResponsePayload: responsePayload,
                    IsSuccess: outcome.IsSuccess,
                    RequestContentType: requestContentType,
                    ResponseContentType: responseContentType,
                    TargetIdentifier: metadata?.TargetIdentifier,
                    ExternalReferenceId: outcome.ExternalReferenceId,
                    ErrorCode: outcome.ErrorCode,
                    ErrorMessage: outcome.ErrorMessage,
                    DurationMs: (int)Math.Min(int.MaxValue, sw.ElapsedMilliseconds)),
                CancellationToken.None);
        }
    }

    private static string? CollectHeaders(
        System.Net.Http.Headers.HttpHeaders primary,
        System.Net.Http.Headers.HttpContentHeaders? contentHeaders)
    {
        IEnumerable<KeyValuePair<string, IEnumerable<string>>> combined = contentHeaders is null
            ? primary
            : primary.Concat(contentHeaders);

        return ThirdPartyPayloadSanitizer.SanitizeHeaders(combined);
    }

    private static async Task<string?> ReadBoundedContentAsync(HttpContent content, CancellationToken cancellationToken)
    {
        string raw = await content.ReadAsStringAsync(cancellationToken);
        if (string.IsNullOrEmpty(raw))
        {
            return null;
        }

        int cap = ThirdPartyApiLogConfig.MaxPayloadLength * 2;
        return raw.Length <= cap ? raw : raw[..cap];
    }
}

public static class ThirdPartyHttpClientExtensions
{
    /// <summary>
    /// Registers a named or typed 3rd-party HttpClient with automatic request/response logging to third_party_api_logs.
    /// </summary>
    public static IHttpClientBuilder AddThirdPartyHttpClient(
        this IServiceCollection services,
        string clientAndApiName,
        Action<HttpClient>? configureClient = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(clientAndApiName);

        IHttpClientBuilder builder = configureClient is null
            ? services.AddHttpClient(clientAndApiName)
            : services.AddHttpClient(clientAndApiName, configureClient);

        return builder.AddHttpMessageHandler(sp =>
            new ThirdPartyApiHttpLoggingInterceptor(
                clientAndApiName,
                sp.GetRequiredService<IThirdPartyApiLogger>()));
    }
}
