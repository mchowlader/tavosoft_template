using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Options;
using TavoSoft.App.Common.Integrations;
using TavoSoft.App.Common.Options;
using TavoSoft.App.Data.Entities;

namespace TavoSoft.App.Common.Notifications;

/// <summary>
/// Alpha Net (api.sms.net.bd) SMS provider.
/// Uses HTTPS POST FormUrlEncodedContent so API keys never leak in request URLs,
/// parses JSON business error codes (including HTTP 200 with non-zero "error" such as 417/421),
/// and relies on ThirdPartyApiHttpLoggingInterceptor to record sanitized request/response logs.
/// </summary>
public sealed class SmsNetBdProvider(
    IHttpClientFactory httpClientFactory,
    IOptions<SmsOptions> options,
    IThirdPartyApiLogger apiLogger) : ISmsProvider, ISmsDiagnosticsProvider
{
    public const string Name = "SmsNetBd";
    public const string HttpClientName = "Sms.SmsNetBd";

    public string ProviderName => Name;

    public async Task<SmsSendResult> SendAsync(
        SmsSendRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        SmsOptions config = options.Value;
        string baseUrl = NormalizeBaseUrl(config.BaseUrl);
        string endpoint = $"{baseUrl}/sendsms";

        if (string.IsNullOrWhiteSpace(config.ApiKey))
        {
            const string missingKeyMessage = "Sms:ApiKey is not configured for SmsNetBd provider.";
            await apiLogger.LogAsync(
                new ThirdPartyApiLogEntry(
                    Direction: ThirdPartyApiDirection.Outbound,
                    ApiName: HttpClientName,
                    Operation: "SendSms",
                    HttpMethod: "POST",
                    Endpoint: endpoint,
                    RequestHeaders: null,
                    RequestPayload: null,
                    ResponseStatusCode: null,
                    ResponseHeaders: null,
                    ResponsePayload: null,
                    IsSuccess: false,
                    TargetIdentifier: request.NormalizedE164Phone,
                    ErrorCode: "CONFIG_MISSING",
                    ErrorMessage: missingKeyMessage),
                cancellationToken);

            return new SmsSendResult(
                IsSuccess: false,
                ProviderName: Name,
                ErrorCode: "CONFIG_MISSING",
                ErrorMessage: missingKeyMessage,
                IsTransientFailure: false);
        }

        // sms.net.bd expects 8801XXXXXXXXX or 01XXXXXXXXX (without leading '+').
        string gatewayRecipient = request.NormalizedE164Phone.TrimStart('+');

        List<KeyValuePair<string, string>> formFields =
        [
            new("api_key", config.ApiKey),
            new("to", gatewayRecipient),
            new("msg", request.Text)
        ];

        if (!string.IsNullOrWhiteSpace(config.SenderId))
        {
            formFields.Add(new KeyValuePair<string, string>("sender_id", config.SenderId.Trim()));
        }

        if (!string.IsNullOrWhiteSpace(config.ContentId))
        {
            formFields.Add(new KeyValuePair<string, string>("content_id", config.ContentId.Trim()));
        }

        using HttpRequestMessage httpRequest = new(HttpMethod.Post, endpoint)
        {
            Content = new FormUrlEncodedContent(formFields)
        };

        ParsedGatewayOutcome? capturedOutcome = null;
        httpRequest.SetThirdPartyCallMetadata(
            operation: "SendSms",
            targetIdentifier: request.NormalizedE164Phone,
            apiName: HttpClientName,
            responseClassifier: (statusCode, body) =>
            {
                capturedOutcome = ParseSendResponse(statusCode, body);
                return new ThirdPartyResponseOutcome(
                    IsSuccess: capturedOutcome.IsSuccess,
                    ExternalReferenceId: capturedOutcome.ExternalReferenceId,
                    ErrorCode: capturedOutcome.ErrorCode,
                    ErrorMessage: capturedOutcome.ErrorMessage);
            });

        HttpClient client = httpClientFactory.CreateClient(HttpClientName);
        try
        {
            using HttpResponseMessage response = await client.SendAsync(httpRequest, cancellationToken);
            ParsedGatewayOutcome resolved = capturedOutcome ?? ParseSendResponse((int)response.StatusCode, null);

            return new SmsSendResult(
                IsSuccess: resolved.IsSuccess,
                ProviderName: Name,
                ExternalReferenceId: resolved.ExternalReferenceId,
                ErrorCode: resolved.ErrorCode,
                ErrorMessage: resolved.ErrorMessage,
                IsTransientFailure: resolved.IsTransient);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new SmsSendResult(
                IsSuccess: false,
                ProviderName: Name,
                ErrorCode: "TIMEOUT",
                ErrorMessage: "SmsNetBd gateway request timed out.",
                IsTransientFailure: true);
        }
        catch (HttpRequestException ex)
        {
            return new SmsSendResult(
                IsSuccess: false,
                ProviderName: Name,
                ErrorCode: "NETWORK_ERROR",
                ErrorMessage: ex.Message,
                IsTransientFailure: true);
        }
    }

    public async Task<SmsBalanceResult> GetBalanceAsync(CancellationToken cancellationToken = default)
    {
        SmsOptions config = options.Value;
        if (string.IsNullOrWhiteSpace(config.ApiKey))
        {
            return new SmsBalanceResult(false, ErrorCode: "CONFIG_MISSING", ErrorMessage: "Sms:ApiKey is not configured.");
        }

        string endpoint = $"{NormalizeBaseUrl(config.BaseUrl)}/user/balance/";
        using HttpRequestMessage httpRequest = new(HttpMethod.Post, endpoint)
        {
            Content = new FormUrlEncodedContent([new KeyValuePair<string, string>("api_key", config.ApiKey)])
        };

        string? balance = null;
        ParsedGatewayOutcome? outcome = null;
        httpRequest.SetThirdPartyCallMetadata(
            operation: "GetBalance",
            apiName: HttpClientName,
            responseClassifier: (statusCode, body) =>
            {
                outcome = ParseBalanceResponse(statusCode, body, out balance);
                return new ThirdPartyResponseOutcome(
                    IsSuccess: outcome.IsSuccess,
                    ErrorCode: outcome.ErrorCode,
                    ErrorMessage: outcome.ErrorMessage);
            });

        HttpClient client = httpClientFactory.CreateClient(HttpClientName);
        using HttpResponseMessage response = await client.SendAsync(httpRequest, cancellationToken);
        ParsedGatewayOutcome resolved = outcome ?? new ParsedGatewayOutcome(false, null, $"HTTP_{(int)response.StatusCode}", response.ReasonPhrase, false);
        return new SmsBalanceResult(resolved.IsSuccess, balance, resolved.ErrorCode, resolved.ErrorMessage);
    }

    public async Task<SmsDeliveryReportResult> GetDeliveryReportAsync(
        string externalRequestId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(externalRequestId);

        SmsOptions config = options.Value;
        if (string.IsNullOrWhiteSpace(config.ApiKey))
        {
            return new SmsDeliveryReportResult(false, ErrorCode: "CONFIG_MISSING", ErrorMessage: "Sms:ApiKey is not configured.");
        }

        string safeId = Uri.EscapeDataString(externalRequestId.Trim());
        string endpoint = $"{NormalizeBaseUrl(config.BaseUrl)}/report/request/{safeId}/";
        using HttpRequestMessage httpRequest = new(HttpMethod.Post, endpoint)
        {
            Content = new FormUrlEncodedContent([new KeyValuePair<string, string>("api_key", config.ApiKey)])
        };

        SmsDeliveryReportResult? reportResult = null;
        httpRequest.SetThirdPartyCallMetadata(
            operation: "GetDeliveryReport",
            targetIdentifier: externalRequestId.Trim(),
            apiName: HttpClientName,
            responseClassifier: (statusCode, body) =>
            {
                ParsedGatewayOutcome parsed = ParseReportResponse(statusCode, body, out SmsDeliveryReportResult report);
                reportResult = report;
                return new ThirdPartyResponseOutcome(
                    IsSuccess: parsed.IsSuccess,
                    ExternalReferenceId: externalRequestId.Trim(),
                    ErrorCode: parsed.ErrorCode,
                    ErrorMessage: parsed.ErrorMessage);
            });

        HttpClient client = httpClientFactory.CreateClient(HttpClientName);
        using HttpResponseMessage _ = await client.SendAsync(httpRequest, cancellationToken);
        return reportResult ?? new SmsDeliveryReportResult(false, ErrorCode: "EMPTY_RESPONSE", ErrorMessage: "No delivery report payload returned.");
    }

    public static ParsedGatewayOutcome ParseSendResponse(int statusCode, string? responseBody)
    {
        bool httpTransient = statusCode is >= 500 or 429 or 408;

        if (string.IsNullOrWhiteSpace(responseBody))
        {
            return new ParsedGatewayOutcome(
                IsSuccess: false,
                ExternalReferenceId: null,
                ErrorCode: $"HTTP_{statusCode}",
                ErrorMessage: $"Empty response from SmsNetBd (HTTP {statusCode}).",
                IsTransient: httpTransient);
        }

        try
        {
            using JsonDocument doc = JsonDocument.Parse(responseBody);
            JsonElement root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return new ParsedGatewayOutcome(false, null, $"HTTP_{statusCode}", "Unexpected non-object JSON response.", httpTransient);
            }

            int errorCode = ReadIntProperty(root, "error") ?? (statusCode is >= 200 and < 300 ? -1 : statusCode);
            string? message = ReadStringProperty(root, "msg");
            string? requestId = null;

            if (root.TryGetProperty("data", out JsonElement dataElem) && dataElem.ValueKind == JsonValueKind.Object)
            {
                requestId = ReadScalarAsString(dataElem, "request_id");
            }

            if (errorCode == 0 && statusCode is >= 200 and < 300)
            {
                return new ParsedGatewayOutcome(
                    IsSuccess: true,
                    ExternalReferenceId: requestId,
                    ErrorCode: null,
                    ErrorMessage: null,
                    IsTransient: false);
            }

            // Error 409 in sms.net.bd means "Unknown error occurred on Server end" (retryable).
            // Errors 400, 403, 405, 410-421 (expired, invalid sender/number, insufficient balance, unverified trial recipient) are non-transient.
            bool isTransient = errorCode == 409 || httpTransient;
            string codeText = errorCode >= 0
                ? errorCode.ToString(CultureInfo.InvariantCulture)
                : $"HTTP_{statusCode}";

            return new ParsedGatewayOutcome(
                IsSuccess: false,
                ExternalReferenceId: requestId,
                ErrorCode: codeText,
                ErrorMessage: string.IsNullOrWhiteSpace(message) ? $"SmsNetBd error {codeText}." : message,
                IsTransient: isTransient);
        }
        catch (JsonException)
        {
            return new ParsedGatewayOutcome(
                IsSuccess: false,
                ExternalReferenceId: null,
                ErrorCode: $"HTTP_{statusCode}",
                ErrorMessage: "Invalid JSON response returned by SmsNetBd.",
                IsTransient: httpTransient);
        }
    }

    private static ParsedGatewayOutcome ParseBalanceResponse(int statusCode, string? responseBody, out string? balance)
    {
        balance = null;
        ParsedGatewayOutcome baseOutcome = ParseSendResponse(statusCode, responseBody);
        if (!baseOutcome.IsSuccess || string.IsNullOrWhiteSpace(responseBody))
        {
            return baseOutcome;
        }

        using JsonDocument doc = JsonDocument.Parse(responseBody);
        if (doc.RootElement.TryGetProperty("data", out JsonElement data) && data.ValueKind == JsonValueKind.Object)
        {
            balance = ReadScalarAsString(data, "balance");
        }

        return baseOutcome;
    }

    private static ParsedGatewayOutcome ParseReportResponse(
        int statusCode,
        string? responseBody,
        out SmsDeliveryReportResult report)
    {
        ParsedGatewayOutcome baseOutcome = ParseSendResponse(statusCode, responseBody);
        if (!baseOutcome.IsSuccess || string.IsNullOrWhiteSpace(responseBody))
        {
            report = new SmsDeliveryReportResult(
                IsSuccess: false,
                ErrorCode: baseOutcome.ErrorCode,
                ErrorMessage: baseOutcome.ErrorMessage);
            return baseOutcome;
        }

        string? reqStatus = null;
        string? reqCharge = null;
        string? recipientStatus = null;

        using JsonDocument doc = JsonDocument.Parse(responseBody);
        if (doc.RootElement.TryGetProperty("data", out JsonElement data) && data.ValueKind == JsonValueKind.Object)
        {
            reqStatus = ReadStringProperty(data, "request_status");
            reqCharge = ReadScalarAsString(data, "request_charge");
            if (data.TryGetProperty("recipients", out JsonElement recipients)
                && recipients.ValueKind == JsonValueKind.Array
                && recipients.GetArrayLength() > 0)
            {
                JsonElement first = recipients[0];
                if (first.ValueKind == JsonValueKind.Object)
                {
                    recipientStatus = ReadStringProperty(first, "status");
                }
            }
        }

        report = new SmsDeliveryReportResult(
            IsSuccess: true,
            RequestStatus: reqStatus,
            RequestCharge: reqCharge,
            RecipientStatus: recipientStatus);
        return baseOutcome;
    }

    private static string NormalizeBaseUrl(string? configured) =>
        string.IsNullOrWhiteSpace(configured)
            ? "https://api.sms.net.bd"
            : configured.Trim().TrimEnd('/');

    private static int? ReadIntProperty(JsonElement obj, string name)
    {
        if (!obj.TryGetProperty(name, out JsonElement prop))
        {
            return null;
        }

        if (prop.ValueKind == JsonValueKind.Number && prop.TryGetInt32(out int num))
        {
            return num;
        }

        if (prop.ValueKind == JsonValueKind.String
            && int.TryParse(prop.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed))
        {
            return parsed;
        }

        return null;
    }

    private static string? ReadStringProperty(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out JsonElement prop) && prop.ValueKind == JsonValueKind.String
            ? prop.GetString()
            : null;

    private static string? ReadScalarAsString(JsonElement obj, string name)
    {
        if (!obj.TryGetProperty(name, out JsonElement prop))
        {
            return null;
        }

        return prop.ValueKind switch
        {
            JsonValueKind.String => prop.GetString(),
            JsonValueKind.Number => prop.GetRawText(),
            _ => null
        };
    }

    public sealed record ParsedGatewayOutcome(
        bool IsSuccess,
        string? ExternalReferenceId,
        string? ErrorCode,
        string? ErrorMessage,
        bool IsTransient);
}
