using System.Text.Json;
using TavoSoft.App.Common.Integrations;
using TavoSoft.App.Data.Entities;

namespace TavoSoft.App.Common.Notifications;

/// <summary>
/// Default local/testing SMS provider ("Database").
/// Makes zero external network calls and records the full request and synthetic response
/// in third_party_api_logs so OTP and SMS workflows can be tested end-to-end without SMS charges.
/// </summary>
public sealed class DatabaseSmsProvider(IThirdPartyApiLogger apiLogger) : ISmsProvider
{
    public const string Name = "Database";
    public const string ApiLogName = "Sms.Database";

    public string ProviderName => Name;

    public async Task<SmsSendResult> SendAsync(
        SmsSendRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        string referenceId = $"db-{Guid.CreateVersion7():N}"[..19];
        string requestJson = JsonSerializer.Serialize(new
        {
            to = request.NormalizedE164Phone,
            msg = request.Text
        });
        string responseJson = JsonSerializer.Serialize(new
        {
            error = 0,
            msg = "Captured locally by DatabaseSmsProvider (no external gateway call).",
            data = new
            {
                request_id = referenceId
            }
        });

        await apiLogger.LogAsync(
            new ThirdPartyApiLogEntry(
                Direction: ThirdPartyApiDirection.Outbound,
                ApiName: ApiLogName,
                Operation: "SendSms",
                HttpMethod: "LOCAL",
                Endpoint: "local://sms-database-sandbox/sendsms",
                RequestHeaders: "Content-Type: application/json",
                RequestPayload: requestJson,
                ResponseStatusCode: StatusCodes.Status200OK,
                ResponseHeaders: "Content-Type: application/json",
                ResponsePayload: responseJson,
                IsSuccess: true,
                RequestContentType: "application/json",
                ResponseContentType: "application/json",
                TargetIdentifier: request.NormalizedE164Phone,
                ExternalReferenceId: referenceId,
                DurationMs: 0),
            cancellationToken);

        return new SmsSendResult(
            IsSuccess: true,
            ProviderName: Name,
            ExternalReferenceId: referenceId);
    }
}
